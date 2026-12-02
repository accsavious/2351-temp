using BYSResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Day34Demo.Data;
using Day34Demo.Models;

namespace Day34Demo.Services;

public class InventoryService(StoreDbContext context)
{
    private readonly StoreDbContext _context = context;

    /// <summary>
    /// [PRE-BUILT] Get all products for display.
    /// </summary>
    public async Task<List<Product>> GetProductsAsync()
    {
        return await _context.Products.ToListAsync();
    }

    /// <summary>
    /// [CODE LIVE] Reserve stock using pessimistic locking.
    /// Instructor implements during Exploring demo.
    /// </summary>
    /// <remarks>
    /// This demo uses SQL Server LocalDB, which supports real row-level locking
    /// with UPDLOCK, ROWLOCK hints. Students will see actual blocking when two
    /// transactions compete for the same row.
    /// </remarks>
    public async Task<Result<Product>> ReserveStockAsync(int productId, int quantity)
    {
        // Forget rows this context already tracks: the locked read would return their stale values
        _context.ChangeTracker.Clear();

        var result = new Result<Product>();

        IDbContextTransaction? transaction = null;

        try
        {
            transaction = await _context.Database.BeginTransactionAsync();

            // wait at most 3 seconds for a locked row, then you get
            // an SQL error 1222
            await _context.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 3000");

            var product = await _context.Products.FromSqlRaw(
                "SELECT * FROM Products WITH (UPDLOCK, ROWLOCK) WHERE ID = {0}",
                productId).FirstOrDefaultAsync();

            // if product null
            if (product is null)
            {
                return result.AddError(
                    new Error("NotFound", $"Product with ID {productId} not found")
                    );
            }

            // simulated delay
            await Task.Delay(5000);

            if (product.StockQuantity < quantity)
            {
                return result.AddError(new Error("InsufficientStock",
                    $"Only {product.StockQuantity} units available for " +
                    $" \"{product.Name}\" but {quantity} requested"));
            }

            product.StockQuantity -= quantity;

            // Write the new stock level
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return result.WithValue(product);
        }

        // Lock timeout (SQL 1222) another transaction held the row too long
        catch (Exception ex) when (ex.Message.Contains("lock request time out", StringComparison.OrdinalIgnoreCase))
        {
            // undo transaction, remove row lock
            await RollbackSafelyAsync(transaction);

            // Drop tracked entities so no stale stock value lingers
            _context.ChangeTracker.Clear();

            // Get the error
            return result.AddError(new Error("LockTimeOut",
                "Could not aquire lock within timeout period," +
                " another transaction is holding the row." +
                " Please try again"));
        }

        catch (Exception ex) when (ex.Message.Contains("deadlock", StringComparison.OrdinalIgnoreCase))
        {
            await RollbackSafelyAsync(transaction);

            // Drop tracked entities so no stale stock value lingers
            _context.ChangeTracker.Clear();

            // Get the error
            return result.AddError(new Error("Deadlock",
                "Your transaction encountered a deadlock." +
                " Please try again"));
        }

        catch (Exception ex) when (ex.Message.Contains("deadlock", StringComparison.OrdinalIgnoreCase))
        {
            await RollbackSafelyAsync(transaction);

            // Drop tracked entities so no stale stock value lingers
            _context.ChangeTracker.Clear();

            // Get the error
            return result.AddError(new Error("Reservation failed",
                "Failed to reserve stock."));
        }

        finally
        {
            if (transaction != null)
                await transaction.DisposeAsync();
        }
    }

    // Rolls back without throwing: a failed rollback must not replace the error the catch returns.
    // Disposing the transaction in finally still ends it.
    private static async Task RollbackSafelyAsync(IDbContextTransaction? transaction)
    {
        if (transaction is null) return;
        try
        {
            await transaction.RollbackAsync();
        }
        catch (Exception)
        {
            // Keep the caller's error: its catch returns that next
        }
    }
}
