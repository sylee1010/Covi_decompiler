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
        if (quantity <= 0) {
            return 0;
        }
        return unitPrice * quantity;
    }

    public String label() {
        return customerName + ":" + quantity + " " + CURRENCY;
    }

    public int discountedPrice(int unitPrice, int discount) {
        int price = totalPrice(unitPrice);
        if (discount <= 0) {
            return price;
        }
        return price - discount;
    }
}
