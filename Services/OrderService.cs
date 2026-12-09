using Microsoft.EntityFrameworkCore;
using OrderManagement.API.Data;
using OrderManagement.API.DTOs;
using OrderManagement.API.Models;

namespace OrderManagement.API.Services;

public enum OrderCreationError
{
    None,
    CustomerNotFound,
    InvalidItems,
    ProductNotFound,
    InsufficientStock
}

public record OrderCreationResult(Order? Order, OrderCreationError Error);

public class OrderService
{
    private readonly ApplicationDbContext _dbContext;

    public OrderService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<List<Order>> GetOrdersAsync(CancellationToken cancellationToken) =>
        _dbContext.Orders
            .AsNoTracking()
            .Include(order => order.Customer)
            .Include(order => order.OrderItems)
                .ThenInclude(item => item.Product)
            .OrderByDescending(order => order.OrderDate)
            .ToListAsync(cancellationToken);

    public Task<Order?> GetOrderAsync(int id, CancellationToken cancellationToken) =>
        _dbContext.Orders
            .AsNoTracking()
            .Include(order => order.Customer)
            .Include(order => order.OrderItems)
                .ThenInclude(item => item.Product)
            .FirstOrDefaultAsync(order => order.Id == id, cancellationToken);

    public async Task<OrderCreationResult> CreateOrderAsync(
        CreateOrderDto request,
        CancellationToken cancellationToken)
    {
        if (request.Items.Count == 0 || request.Items.Any(item => item.Quantity <= 0))
        {
            return new OrderCreationResult(null, OrderCreationError.InvalidItems);
        }

        var customer = await _dbContext.Customers.FirstOrDefaultAsync(
            item => item.Id == request.CustomerId,
            cancellationToken);
        if (customer is null)
        {
            return new OrderCreationResult(null, OrderCreationError.CustomerNotFound);
        }

        var quantities = request.Items
            .GroupBy(item => item.ProductId)
            .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Quantity));
        if (quantities.Values.Any(quantity => quantity > int.MaxValue))
        {
            return new OrderCreationResult(null, OrderCreationError.InvalidItems);
        }

        var products = await _dbContext.Products
            .Where(product => quantities.Keys.Contains(product.Id) && product.IsActive)
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        if (products.Count != quantities.Count)
        {
            return new OrderCreationResult(null, OrderCreationError.ProductNotFound);
        }

        foreach (var (productId, quantity) in quantities)
        {
            if (products[productId].StockQuantity < quantity)
            {
                return new OrderCreationResult(null, OrderCreationError.InsufficientStock);
            }
        }

        var order = new Order
        {
            CustomerId = customer.Id,
            Customer = customer,
            Status = "Pending"
        };

        foreach (var item in request.Items)
        {
            var product = products[item.ProductId];
            var orderItem = new OrderItem
            {
                ProductId = product.Id,
                Product = product,
                Quantity = item.Quantity,
                UnitPrice = product.Price,
                TotalPrice = product.Price * item.Quantity
            };

            order.OrderItems.Add(orderItem);
            order.TotalAmount += orderItem.TotalPrice;
        }

        foreach (var (productId, quantity) in quantities)
        {
            products[productId].StockQuantity -= (int)quantity;
            products[productId].UpdatedAt = DateTime.UtcNow;
        }

        _dbContext.Orders.Add(order);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new OrderCreationResult(order, OrderCreationError.None);
    }
}