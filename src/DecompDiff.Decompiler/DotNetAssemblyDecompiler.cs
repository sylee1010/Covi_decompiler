using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using ICSharpCode.Decompiler;
using IlDecompilerSettings = ICSharpCode.Decompiler.DecompilerSettings;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.CSharp.ProjectDecompiler;
using ICSharpCode.Decompiler.Metadata;
using ICSharpCode.Decompiler.TypeSystem;
using DecompDiff.Core.Models;

namespace DecompDiff.Decompiler;

public sealed class DotNetDecompiler
{
    public string EngineName => "ILSpy";

    public string EngineVersion { get; } = typeof(CSharpDecompiler).Assembly.GetName().Version?.ToString() ?? "";

    public DotNetAssemblySession Open(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new InvalidOperationException("어셈블리 파일을 찾을 수 없습니다.");
        }

        MetadataFile file;
        try
        {
            file = new PEFile(path);
        }
        catch (Exception exception) when (exception is BadImageFormatException or InvalidOperationException or IOException)
        {
            throw new InvalidOperationException("관리되는 .NET 어셈블리를 열 수 없습니다. " + exception.Message, exception);
        }

        if (file.CorHeader is null || !file.Metadata.IsAssembly)
        {
            file.Dispose();
            throw new InvalidOperationException("관리되는 .NET 어셈블리가 아닙니다.");
        }

        try
        {
            var settings = new IlDecompilerSettings();
            var resolver = new UniversalAssemblyResolver(path, throwOnError: false, targetFramework: null);
            var typeSystem = new DecompilerTypeSystem(file, resolver, settings);
            return new DotNetAssemblySession(file, resolver, settings, typeSystem, EngineName, EngineVersion);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }
}

public sealed class DotNetAssemblySession : IDisposable
{
    private readonly MetadataFile _file;
    private readonly UniversalAssemblyResolver _resolver;
    private readonly IlDecompilerSettings _settings;
    private readonly DecompilerTypeSystem _typeSystem;
    private readonly object _gate = new();
    private readonly string _engineName;
    private readonly string _engineVersion;
    private bool _disposed;

    internal DotNetAssemblySession(
        MetadataFile file,
        UniversalAssemblyResolver resolver,
        IlDecompilerSettings settings,
        DecompilerTypeSystem typeSystem,
        string engineName,
        string engineVersion)
    {
        _file = file;
        _resolver = resolver;
        _settings = settings;
        _typeSystem = typeSystem;
        _engineName = engineName;
        _engineVersion = engineVersion;
        (Info, Roots) = Build();
    }

    public DotNetAssemblyInfo Info { get; }

    public IReadOnlyList<DotNetNode> Roots { get; }

    public string Decompile(DotNetNode node)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_gate)
        {
            return node.Kind switch
            {
                DotNetNodeKind.Assembly => DecompileAssembly(),
                DotNetNodeKind.Namespace => DecompileNamespace(node),
                DotNetNodeKind.Type or DotNetNodeKind.Field or DotNetNodeKind.Property or DotNetNodeKind.Event or DotNetNodeKind.Method
                    => DecompileToken(node.Token),
                _ => ""
            };
        }
    }

    public string DecompileWholeModule()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_gate)
        {
            return CreateDecompiler().DecompileWholeModuleAsString();
        }
    }

    public IReadOnlyList<string> ExportProject(string directory, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException("저장 폴더가 없습니다.");
        }

        Directory.CreateDirectory(directory);
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var exporter = new WholeProjectDecompiler(_resolver);
            exporter.DecompileProject(_file, directory, cancellationToken);
            return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _file.Dispose();
    }

    private (DotNetAssemblyInfo Info, IReadOnlyList<DotNetNode> Roots) Build()
    {
        var reader = _file.Metadata;
        var definition = reader.GetAssemblyDefinition();
        var assemblyName = reader.GetString(definition.Name);
        var version = definition.Version.ToString();
        var types = _typeSystem.MainModule.TypeDefinitions
            .Where(type => !string.Equals(type.Name, "<Module>", StringComparison.Ordinal))
            .ToList();
        var topLevel = types.Where(type => type.DeclaringTypeDefinition is null).ToList();
        var namespaces = topLevel
            .GroupBy(type => string.IsNullOrWhiteSpace(type.Namespace) ? "(전역 네임스페이스)" : type.Namespace)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new DotNetNode
            {
                Name = group.Key,
                KindLabel = "네임스페이스",
                Kind = DotNetNodeKind.Namespace,
                Children = group
                    .OrderBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(CreateTypeNode)
                    .ToList()
            })
            .ToList();
        var root = new DotNetNode
        {
            Name = assemblyName,
            KindLabel = "어셈블리",
            Kind = DotNetNodeKind.Assembly,
            Children = namespaces
        };
        var info = new DotNetAssemblyInfo
        {
            Path = _file.FileName,
            Name = assemblyName,
            Version = version,
            Runtime = reader.MetadataVersion,
            TypeCount = types.Count
        };
        return (info, new[] { root });
    }

    private DotNetNode CreateTypeNode(ITypeDefinition type)
    {
        var children = new List<DotNetNode>();
        children.AddRange(type.GetFields(field => field.DeclaringTypeDefinition == type, GetMemberOptions.IgnoreInheritedMembers)
            .OrderBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
            .Select(field => Member(field.Name, "필드", DotNetNodeKind.Field, field)));
        children.AddRange(type.GetProperties(property => property.DeclaringTypeDefinition == type, GetMemberOptions.IgnoreInheritedMembers)
            .OrderBy(property => property.Name, StringComparer.OrdinalIgnoreCase)
            .Select(property => Member(property.Name, "속성", DotNetNodeKind.Property, property)));
        children.AddRange(type.GetEvents(@event => @event.DeclaringTypeDefinition == type, GetMemberOptions.IgnoreInheritedMembers)
            .OrderBy(@event => @event.Name, StringComparer.OrdinalIgnoreCase)
            .Select(@event => Member(@event.Name, "이벤트", DotNetNodeKind.Event, @event)));
        children.AddRange(type.GetMethods(method => method.DeclaringTypeDefinition == type && !method.IsAccessor, GetMemberOptions.IgnoreInheritedMembers)
            .OrderBy(method => method.Name, StringComparer.OrdinalIgnoreCase)
            .Select(method => Member(MethodLabel(method), "메서드", DotNetNodeKind.Method, method)));
        children.AddRange(type.GetNestedTypes(nested => nested.DeclaringTypeDefinition == type, GetMemberOptions.IgnoreInheritedMembers)
            .Select(nested => nested.GetDefinition())
            .Where(nested => nested is not null)
            .Cast<ITypeDefinition>()
            .OrderBy(nested => nested.Name, StringComparer.OrdinalIgnoreCase)
            .Select(CreateTypeNode));
        return new DotNetNode
        {
            Name = TypeLabel(type),
            KindLabel = KindLabel(type.Kind),
            Kind = DotNetNodeKind.Type,
            Token = TokenOf(type),
            IsCompilerGenerated = IsGenerated(type.Name),
            Children = children
        };
    }

    private static DotNetNode Member(string name, string kindLabel, DotNetNodeKind kind, IEntity entity) => new()
    {
        Name = name,
        KindLabel = kindLabel,
        Kind = kind,
        Token = TokenOf(entity),
        IsCompilerGenerated = IsGenerated(entity.Name)
    };

    private string DecompileAssembly()
    {
        var reader = _file.Metadata;
        var definition = reader.GetAssemblyDefinition();
        var builder = new StringBuilder();
        builder.AppendLine("// " + _file.FileName);
        builder.AppendLine("// " + reader.GetString(definition.Name) + " " + definition.Version);
        builder.AppendLine("// 런타임 " + reader.MetadataVersion);
        builder.AppendLine("// 엔진 " + _engineName + " " + _engineVersion);
        builder.AppendLine("// 참조");
        foreach (var handle in reader.AssemblyReferences)
        {
            var reference = reader.GetAssemblyReference(handle);
            builder.AppendLine("// - " + reader.GetString(reference.Name) + " " + reference.Version);
        }

        builder.AppendLine();
        builder.Append(CreateDecompiler().DecompileModuleAndAssemblyAttributesToString());
        return builder.ToString();
    }

    private static string DecompileNamespace(DotNetNode node)
    {
        var builder = new StringBuilder();
        builder.AppendLine("// 네임스페이스 " + node.Name);
        foreach (var child in node.Children.Where(child => child.Kind == DotNetNodeKind.Type))
        {
            builder.AppendLine("// " + child.KindLabel + " " + child.Name);
        }

        return builder.ToString();
    }

    private string DecompileToken(int token)
    {
        if (token == 0)
        {
            return "// 이 항목의 메타데이터 토큰이 없습니다.";
        }

        return CreateDecompiler().DecompileAsString(new[] { MetadataTokens.EntityHandle(token) });
    }

    private CSharpDecompiler CreateDecompiler() => new(_file, _resolver, _settings);

    private static int TokenOf(IEntity entity) => MetadataTokens.GetToken(entity.MetadataToken);

    private static string MethodLabel(IMethod method)
    {
        var name = method.Name switch
        {
            ".ctor" => "생성자",
            ".cctor" => "정적 생성자",
            _ => method.Name
        };
        var parameters = string.Join(", ", method.Parameters.Select(parameter => parameter.Type.Name));
        return name + "(" + parameters + ")";
    }

    private static string TypeLabel(ITypeDefinition type)
    {
        var count = type.TypeParameters.Count;
        return count == 0 ? type.Name : type.Name + "<" + new string(',', count - 1) + ">";
    }

    private static string KindLabel(TypeKind kind) => kind switch
    {
        TypeKind.Interface => "인터페이스",
        TypeKind.Struct => "구조체",
        TypeKind.Enum => "열거형",
        TypeKind.Delegate => "대리자",
        _ => "클래스"
    };

    private static bool IsGenerated(string name) => name.Contains('<') || name.Contains('>');
}
