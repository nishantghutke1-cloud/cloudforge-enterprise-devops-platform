using Microsoft.EntityFrameworkCore;
using OrderManagement.API.Data;
using OrderManagement.API.DTOs;
using OrderManagement.API.Models;

namespace OrderManagement.API.Services;

public class ProductService
{
    private readonly ApplicationDbContext _dbContext;

    public ProductService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<List<Product>> GetProductsAsync(CancellationToken cancellationToken) =>
        _dbContext.Products
            .AsNoTracking()
            .Where(product => product.IsActive)
            .OrderBy(product => product.Name)
            .ToListAsync(cancellationToken);

    public Task<Product?> GetProductAsync(int id, CancellationToken cancellationToken) =>
        _dbContext.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(
                product => product.Id == id && product.IsActive,
                cancellationToken);

    public async Task<Product?> CreateProductAsync(
        CreateProductDto request,
        CancellationToken cancellationToken)
    {
        var sku = request.SKU.Trim();
        if (await _dbContext.Products.AnyAsync(
                product => product.SKU == sku,
                cancellationToken))
        {
            return null;
        }

        var product = new Product
        {
            Name = request.Name.Trim(),
            SKU = sku,
            Price = request.Price,
            StockQuantity = request.StockQuantity
        };

        _dbContext.Products.Add(product);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return product;
    }

    public async Task<(Product? Product, bool SkuConflict)> UpdateProductAsync(
        int id,
        CreateProductDto request,
        CancellationToken cancellationToken)
    {
        var product = await _dbContext.Products.FirstOrDefaultAsync(
            item => item.Id == id && item.IsActive,
            cancellationToken);
        if (product is null)
        {
            return (null, false);
        }

        var sku = request.SKU.Trim();
        if (await _dbContext.Products.AnyAsync(
                item => item.Id != id && item.SKU == sku,
                cancellationToken))
        {
            return (product, true);
        }

        product.Name = request.Name.Trim();
        product.SKU = sku;
        product.Price = request.Price;
        product.StockQuantity = request.StockQuantity;
        product.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return (product, false);
    }

    public async Task<bool> DeactivateProductAsync(int id, CancellationToken cancellationToken)
    {
        var product = await _dbContext.Products.FirstOrDefaultAsync(
            item => item.Id == id && item.IsActive,
            cancellationToken);
        if (product is null)
        {
            return false;
        }

        product.IsActive = false;
        product.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }
}