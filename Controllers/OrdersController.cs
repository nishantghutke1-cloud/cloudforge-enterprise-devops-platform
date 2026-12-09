using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderManagement.API.Data;
using OrderManagement.API.DTOs;
using OrderManagement.API.Models;

namespace OrderManagement.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public OrdersController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<OrderDto>>> GetOrders()
    {
        var orders = await _context.Orders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.OrderItems)
                .ThenInclude(i => i.Product)
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();

        return Ok(orders.Select(ToDto));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> GetOrder(int id)
    {
        var order = await _context.Orders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.OrderItems)
                .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order is null)
            return NotFound(new { message = "Order not found." });

        return Ok(ToDto(order));
    }

    [HttpPost]
    public async Task<ActionResult<OrderDto>> CreateOrder(CreateOrderDto request)
    {
        if (request.Items is null || request.Items.Count == 0)
            return BadRequest(new { message = "An order must contain at least one item." });

        if (request.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
            return BadRequest(new { message = "Each product must appear only once per order. Combine its quantities." });

        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            var customer = await _context.Customers
                .FirstOrDefaultAsync(c => c.Id == request.CustomerId);

            if (customer is null)
                return NotFound(new { message = "Customer not found." });

            var order = new Order
            {
                CustomerId = customer.Id,
                OrderDate = DateTime.UtcNow,
                Status = "Pending",
                TotalAmount = 0
            };

            decimal total = 0;

            foreach (var item in request.Items)
            {
                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.Id == item.ProductId);

                if (product is null)
                    return BadRequest(new { message = $"Product {item.ProductId} was not found." });

                if (!product.IsActive)
                    return BadRequest(new { message = $"Product {product.Name} is inactive." });

                if (product.StockQuantity < item.Quantity)
                    return Conflict(new { message = $"Insufficient stock for {product.Name}. Available: {product.StockQuantity}." });

                var lineTotal = product.Price * item.Quantity;

                if (lineTotal > 9999999999999999m ||
                    total + lineTotal > 9999999999999999m)
                    return BadRequest(new { message = "Order total exceeds the supported limit." });

                order.OrderItems.Add(new OrderItem
                {
                    ProductId = product.Id,
                    Quantity = item.Quantity,
                    UnitPrice = product.Price,
                    TotalPrice = lineTotal
                });

                product.StockQuantity -= item.Quantity;
                total += lineTotal;
            }

            order.TotalAmount = total;

            _context.Orders.Add(order);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            var savedOrder = await _context.Orders
                .AsNoTracking()
                .Include(o => o.Customer)
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.Product)
                .FirstAsync(o => o.Id == order.Id);

            return CreatedAtAction(
                nameof(GetOrder),
                new { id = savedOrder.Id },
                ToDto(savedOrder));
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateOrderStatus(
        int id,
        UpdateOrderStatusDto request)
    {
        var newStatus = request.Status.Trim();

        var allowedStatuses = new[]
        {
            "Pending", "Processing", "Shipped", "Delivered", "Cancelled"
        };

        if (!allowedStatuses.Contains(newStatus, StringComparer.OrdinalIgnoreCase))
            return BadRequest(new { message = "Invalid status." });

        var order = await _context.Orders
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order is null)
            return NotFound(new { message = "Order not found." });

        newStatus = allowedStatuses.First(
            s => s.Equals(newStatus, StringComparison.OrdinalIgnoreCase));

        if (order.Status is "Cancelled" or "Delivered")
            return Conflict(new { message = "A cancelled or delivered order cannot be changed." });

        if (newStatus == "Cancelled")
            return BadRequest(new { message = "Use DELETE /api/orders/{id} to cancel an order and restore inventory." });

        if (newStatus == "Pending" || newStatus == "Cancelled" &&
            order.Status != "Pending")
            return BadRequest(new { message = "Invalid status transition." });

        var transitions = new Dictionary<string, string[]>
        {
            ["Pending"] = new[] { "Processing" },
            ["Processing"] = new[] { "Shipped" },
            ["Shipped"] = new[] { "Delivered" }
        };

        if (!transitions.TryGetValue(order.Status, out var nextStatuses) ||
            !nextStatuses.Contains(newStatus))
            return Conflict(new { message = $"Cannot change status from {order.Status} to {newStatus}." });

        order.Status = newStatus;
        await _context.SaveChangesAsync();

        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> CancelOrder(int id)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            var order = await _context.Orders
                .Include(o => o.OrderItems)
                .FirstOrDefaultAsync(o => o.Id == id);

            if (order is null)
                return NotFound(new { message = "Order not found." });

            if (order.Status != "Pending" && order.Status != "Processing")
                return Conflict(new { message = "Only Pending or Processing orders can be cancelled." });

            foreach (var item in order.OrderItems)
            {
                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.Id == item.ProductId);

                if (product is not null)
                    product.StockQuantity = checked(product.StockQuantity + item.Quantity);
            }

            order.Status = "Cancelled";

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return NoContent();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private static OrderDto ToDto(Order order)
    {
        return new OrderDto
        {
            Id = order.Id,
            CustomerId = order.CustomerId,
            CustomerName = order.Customer?.Name ?? string.Empty,
            OrderDate = order.OrderDate,
            Status = order.Status,
            TotalAmount = order.TotalAmount,
            Items = order.OrderItems.Select(i => new OrderItemDto
            {
                ProductId = i.ProductId,
                ProductName = i.Product?.Name ?? string.Empty,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                TotalPrice = i.TotalPrice
            }).ToList()
        };
    }
}
