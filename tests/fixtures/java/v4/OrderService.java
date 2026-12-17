package sample;

public class OrderService {
    public static final int MAX_ITEMS = 10;
    public static final String CURRENCY = "KRW";

    private final String customerName;
    private int quantity;

    public OrderService(String customerName, int quantity) {
        this.customerName = customerName;
        this.quantity = quantity;
    }

    public int totalPrice(int unitPrice) {
        if (quantity <= 0 || unitPrice <= 0) {
            return 0;
        }
        int net = unitPrice * quantity;
        int tax = net / 10;
        return net + tax;
    }

    public String label() {
        return customerName + ":" + quantity + " " + CURRENCY;
    }
}
