using Grpc.Core;
using Microsoft.AspNetCore.Components;
using CampusStore.Protos;

namespace Day22Practice.Client.Components.Pages;

public partial class OrderStream : ComponentBase, IDisposable
{
    [Inject]
    private OrderManagement.OrderManagementClient OrderClient { get; set; } = default!;

    private List<Order> OrderList { get; set; } = [];
    private bool IsStreaming { get; set; }
    private string? ErrorMessage { get; set; }

    private CancellationTokenSource? _cts;

    private async Task LoadStreamAsync()
    {
        try
        {
            IsStreaming = true;
            ErrorMessage = null;
            OrderList.Clear();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            StateHasChanged();

            using var call = OrderClient.StreamOrders(
                new StreamOrdersRequest(),
                cancellationToken: _cts.Token
                );

            await foreach (var order in call.ResponseStream.ReadAllAsync())
            {
                OrderList.Add(order);
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled
            && _cts?.IsCancellationRequested == true) {}

        catch (OperationCanceledException) when (_cts?.IsCancellationRequested == true) {}
        catch (RpcException ex)
        {
            ErrorMessage = $"Streaming error: {ex.Status.Detail}";
        }
        finally
        {
            IsStreaming = false;
        }

    }

    private void StopStream()
    {
        _cts?.Cancel();
    }
    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
