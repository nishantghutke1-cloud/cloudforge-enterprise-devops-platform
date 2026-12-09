using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderManagement.API.Data;
using OrderManagement.API.DTOs;
using OrderManagement.API.Models;

namespace OrderManagement.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CustomersController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;

    public CustomersController(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<CustomerDto>>> GetCustomers(
        CancellationToken cancellationToken)
    {
        var customers = await _dbContext.Customers
            .AsNoTracking()
            .OrderBy(customer => customer.Name)
            .ToListAsync(cancellationToken);

        return Ok(customers.Select(ToDto));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CustomerDto>> GetCustomer(
        int id,
        CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        return customer is null ? NotFound() : Ok(ToDto(customer));
    }

    [HttpPost]
    public async Task<ActionResult<CustomerDto>> CreateCustomer(
        CreateCustomerDto request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        if (await _dbContext.Customers.AnyAsync(
                customer => customer.Email == email,
                cancellationToken))
        {
            return Conflict(new { message = "A customer with this email already exists." });
        }

        var customer = new Customer
        {
            Name = request.Name.Trim(),
            Email = email,
            Phone = request.Phone.Trim(),
            CompanyName = request.CompanyName.Trim()
        };

        _dbContext.Customers.Add(customer);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetCustomer), new { id = customer.Id }, ToDto(customer));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CustomerDto>> UpdateCustomer(
        int id,
        CreateCustomerDto request,
        CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers.FirstOrDefaultAsync(
            item => item.Id == id,
            cancellationToken);
        if (customer is null)
        {
            return NotFound();
        }

        var email = request.Email.Trim();
        if (await _dbContext.Customers.AnyAsync(
                item => item.Id != id && item.Email == email,
                cancellationToken))
        {
            return Conflict(new { message = "A customer with this email already exists." });
        }

        customer.Name = request.Name.Trim();
        customer.Email = email;
        customer.Phone = request.Phone.Trim();
        customer.CompanyName = request.CompanyName.Trim();
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToDto(customer));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteCustomer(int id, CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers.FirstOrDefaultAsync(
            item => item.Id == id,
            cancellationToken);
        if (customer is null)
        {
            return NotFound();
        }

        if (await _dbContext.Orders.AnyAsync(order => order.CustomerId == id, cancellationToken))
        {
            return Conflict(new { message = "Customers with existing orders cannot be deleted." });
        }

        _dbContext.Customers.Remove(customer);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static CustomerDto ToDto(Customer customer) =>
        new()
        {
            Id = customer.Id,
            Name = customer.Name,
            Email = customer.Email,
            Phone = customer.Phone,
            CompanyName = customer.CompanyName,
            CreatedAt = customer.CreatedAt
        };
}