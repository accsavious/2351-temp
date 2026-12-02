using BYSResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Day32Demo.Data;
using Day32Demo.Models;

namespace Day32Demo.Services;

// Every method creates its own short-lived DbContext from the factory.
// Nothing is tracked between clicks, so the only "old version" in play
// is the RowVersion the page read when it loaded the product.
public class ProductService(IDbContextFactory<StoreDbContext> factory)
{
    private readonly IDbContextFactory<StoreDbContext> _factory = factory;

    /// <summary>
    /// [PRE-BUILT] Read one product for the edit form. The page keeps the copy,
    /// including the RowVersion it read, until the user saves.
    /// </summary>
    public async Task<Product?> GetProductAsync(int productId)
    {
        // A context for this one read, disposed when the method returns
        await using var context = await _factory.CreateDbContextAsync();
        // AsNoTracking: the page holds the copy, not a change tracker
        return await context.Products.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == productId);
    }

    /// <summary>
    /// [CODE LIVE] Save the new price, checked against the RowVersion the page read
    /// when it loaded the product. Instructor implements during Exploring demo.
    /// </summary>
    public async Task<Result<Product>> UpdateWithConflictResolutionAsync(
        int productId, decimal newPrice, Guid originalRowVersion, string strategy)
    {
        var result = new Result<Product>();

        // set up a context instance
        await using var context = await _factory.CreateDbContextAsync();

        var product = await context.Products.FindAsync(productId);

        if (product is null)
        {
            return result.AddError(new Error("NotFound", $"Product with id {productId} not found"));
        }

        // Tell Efcore which version this user read when the form loaded
        // The updates where clause uses this value, not the one FindAsync found
        context.Entry(product).Property(p => p.RowVersion).OriginalValue = originalRowVersion;

        product.Price = newPrice;

        try
        {
            // do the update, where Id = @id, and RowVersion = @originalRowVerison
            await context.SaveChangesAsync();

            return result.WithValue(product);
        }

        // this happens when someone tries to update,
        // but someone already changed the instance,
        // which updated the guid
        catch(DbUpdateConcurrencyException ex)
        {
            // the entry that lost the race
            var entry = ex.Entries.Single();

            PropertyValues? databaseValues;
            try
            {
                // re-read the row how it is
                databaseValues = await entry.GetDatabaseValuesAsync();
            }
            // re-read failed? report conflict, dont crash the page
            catch (Exception)
            {
                return result.AddError(
                    new Error("Conflict",
                    "Another user user changed this product, reloading it failed " +
                    "Reload the page and try again"
                    ));
            }
            if (databaseValues is null)
            {
                return result.AddError(new Error("Deleted", "Product was deleted by another user"));
            }
            // Typed copy of the row as it is with the other users change

            var dbProduct = (Product)databaseValues.ToObject();

            // first person wins? Keep their value, send nothing
            if (strategy == "database-wins")
            {
                return result.AddError(new Error("Conflict",
                    $"Kept database values. Current price: {dbProduct.Price:C}"));
            }
            
            // Client wins: force edit through
            if (strategy == "client-wins")
            {
                entry.OriginalValues.SetValues(databaseValues);

                await context.SaveChangesAsync();

                return result.WithValue(product);
            }

            // Default, report both versions
            return result.AddError(new Error(
                "Conflict",
                $"DB price: {dbProduct.Price:C}, your price: {newPrice:C}. " +
                "Choose a resolution strategy"
                ));
        }
    }
}
