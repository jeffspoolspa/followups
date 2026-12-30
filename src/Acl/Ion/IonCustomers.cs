using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Ion;

/// <summary>Customers, from ionservice (its docs/client-guide.md).</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
public sealed class IonCustomers(HttpClient ionservice) : ICustomers
{
    public async Task<string?> EmailOf(Customer customer, CancellationToken cancel)
    {
        try
        {
            using var answer = await ionservice.GetAsync($"v2/customers/{Uri.EscapeDataString(customer.Id)}", cancel);
            if (answer.StatusCode == HttpStatusCode.NotFound) return null;
            answer.EnsureSuccessStatusCode();
            // ION's one field can hold several addresses. The office can change which one it goes to
            return (await answer.Content.ReadFromJsonAsync<Row>(cancel))?.Customer.Email?.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        }
        catch (Exception failed) when (failed is HttpRequestException or JsonException || (failed is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            throw new CantLookUp("The customer's email address", failed);
        }
    }

    private sealed record Row(Person Customer);
    private sealed record Person(string? Email);
}
