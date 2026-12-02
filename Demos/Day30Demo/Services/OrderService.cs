using BYSResults;
using Day30Demo.Data;
using Day30Demo.Models;
using Microsoft.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace Day30Demo.Services;

public class OrderService(StoreDbContext context) : IOrderService
{
    private readonly StoreDbContext _context = context;

    /// <summary>
    /// [PRE-BUILT] The READ side of the graph.
    /// Include reaches from the parent to its children; ThenInclude reaches one level
    /// further, from each child to ITS product. Order -> Items -> Product.
    /// AsNoTracking because this copy is only ever displayed, never saved.
    /// </summary>
    public async Task<Result<OrderView>> GetOrderAsync(int orderId)
    {
        var result = new Result<OrderView>();

        var order = await _context.Orders
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order is null)
        {
            result.AddError(new Error("Not Found", $"Order {orderId} does not exist"));
            return result;
        }

        return result.WithValue(ToView(order));
    }

    /// <summary>
    /// [CODE LIVE] ONE method that both ADDS a new order and EDITS an existing one,
    /// parent and children saved together in a single save.
    /// Typed during the Exploring demo — see Instructor-Reference/demo-script.md.
    /// </summary>
    public async Task<Result<OrderView>> AddEditOrderAsync(OrderView view)
    {
        var result = new Result<OrderView>();

        #region T1 Input/Parameters
        if (string.IsNullOrWhiteSpace(view.CustomerName))
            result.AddError(new Error("Validation", "Customer name is required"));
        
        // over 200 chars
        if (view.CustomerName.Length > 200)
            result.AddError(new Error("Validation", $"Customer cannot exceed 200 characters, got {view.CustomerName.Length}"));

        var activeLines = view.Lines.Where(l => !l.IsRemoved).ToList();
        if (activeLines.Count <= 0)
            result.AddError(new Error("Validation", $"An order needs at least one line"));
        
        for (var i = 0; i < view.Lines.Count; i++)
        {
            var line = view.Lines[i];
            if (line.IsRemoved) continue;

            // no product chose on this line yet
            if (line.ProductId <= 0)
                result.AddError(new Error("Validation", $"Line {i+1}: choose a product"));

            if (line.Quantity <= 0)
                result.AddError(new Error("Validation", $"Line {i + 1}: quantity must be at least one, or be removed"));

            if (line.UnitPrice < 0)
                result.AddError(new Error("Validation", $"Line {i + 1}: price can't be negative"));


        }
        var duplicates = activeLines.Where(l => l.ProductId > 0)
            .GroupBy(l => l.ProductId)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key);

        foreach(var productId in duplicates)
            result.AddError(new Error("Validation", $"Product with id {productId}: price can't be negative"));

        if (result.IsFailure) return result;
        #endregion

        #region T2: Data
        var order = view.Id == 0 ?
            new Order { OrderDate = DateTime.Now }
            :
            await _context.Orders.Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == view.Id);

        if (order is null)
            return result.AddError(new Error("NotFound", $"Order with id {view.Id} does not exist"));

        order.CustomerName = view.CustomerName.Trim();
        
        foreach (var line in view.Lines)
        {
            var item = line.Id <= 0 ? null : order.Items.FirstOrDefault(i => i.Id == line.Id);

            if (item is null)
            {
                if (line.IsRemoved) continue;

                order.Items.Add(new OrderItem
                {
                    ProductId = line.ProductId,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice,
                    IsRemoved = false
                });
            }
            else
            {
                item.ProductId = line.ProductId;
                item.Quantity = line.Quantity;
                item.UnitPrice = line.UnitPrice;
                item.IsRemoved = line.IsRemoved;
            }
        }
        order.Total = order.Items.Where(l => !l.IsRemoved).Sum(l => l.Quantity * l.UnitPrice);
        if (order.Id == 0)
            _context.Orders.Add(order);
        #endregion

        // Failed save becomes an error result, not an exception

        try
        {
            await _context.SaveChangesAsync();
        }
        // db refuses the save
        catch (DbUpdateException ex)
        {
            _context.ChangeTracker.Clear();
            result.AddError(new Error("Database", ex.InnerException?.Message ?? ex.Message));
        }

        catch (Exception ex)
        {
            _context.ChangeTracker.Clear();
            result.AddError(new Error("Internal", $"Saving the order failed {ex.Message}"));
        }

        // Re-read by the orders real id
        return await GetOrderAsync(order.Id);

        // [CODE LIVE] Typed during the demo, in this order:
        //   1. Tier 1 INPUT validation — customer name, at least one line, and per
        //      line a product / quantity >= 1 / price >= 0. (The duplicate-product
        //      check is in demo/finished but is NOT typed live — students add it in
        //      Practice 1.)
        //      Accumulate every error, then return before touching the database.
        //   2. Load or create the parent WITH its children (.Include(o => o.Items)).
        //      Id == 0 -> new Order. A non-zero Id that misses -> Error("Not Found").
        //   3. Copy the parent scalars across from the view.
        //   4. Per line: match by Id -> update it; no match -> order.Items.Add(new
        //      OrderItem). A removed line sets IsRemoved and keeps its row.
        //   5. Recompute order.Total from the non-removed children.
        //   6. Only a NEW parent needs _context.Orders.Add(order) — an existing one has
        //      been tracked since step 2, so it needs no Update() call.
        //   7. ONE SaveChangesAsync in try/catch; ChangeTracker.Clear() on failure.
        //   8. Re-read the saved graph by its real id and return it.

        throw new NotImplementedException("Typed live during the demo");
    }

    /// <summary>[PRE-BUILT] Products available to put on a line.</summary>
    public async Task<List<Product>> GetProductsAsync() =>
        await _context.Products.AsNoTracking().OrderBy(p => p.Name).ToListAsync();

    /// <summary>[PRE-BUILT] Flattens a tracked entity graph into the disconnected view.</summary>
    private static OrderView ToView(Order order) => new()
    {
        Id = order.Id,
        CustomerName = order.CustomerName,
        OrderDate = order.OrderDate,
        Total = order.Total,
        Lines = order.Items.Select(i => new OrderLineView
        {
            Id = i.Id,
            ProductId = i.ProductId,
            Description = i.Product?.Name ?? $"Product {i.ProductId}",
            Quantity = i.Quantity,
            UnitPrice = i.UnitPrice,
            IsRemoved = i.IsRemoved
        }).ToList()
    };
}
