using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;

namespace DecompDiff.Decompiler;

public static class DecompilerEngineFactory
{
    public static IDecompilerEngine Create(DecompilerSettings settings, IProcessExecutor processes, IWorkLogger logger)
    {
        var engine = (settings.Engine ?? "cfr").Trim();
        if (engine.Equals("vineflower", StringComparison.OrdinalIgnoreCase))
        {
            return new VineflowerDecompiler(settings, processes, logger);
        }

        return new CfrDecompiler(settings, processes, logger);
    }
}
