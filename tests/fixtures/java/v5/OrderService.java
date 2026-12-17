package sample;

public class OrderService {
    public static final int MAX_ITEMS = 20;
    public static final String CURRENCY = "USD";

    private final String customerName;
    private int quantity;
    private final double taxRate;

    public OrderService(String customerName, int quantity, double taxRate) {
        this.customerName = customerName;
        this.quantity = quantity;
        this.taxRate = taxRate;
    }

    public int totalPrice(int unitPrice) {
        if (quantity <= 0) {
            return 0;
        }
        return unitPrice * quantity;
    }

    public String label() {
        return customerName + ":" + quantity + " " + CURRENCY + " tax=" + taxRate;
    }
}
