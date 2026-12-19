using System.Net;
using Faro.Billing.Contracts;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Faro.Api.Infrastructure;

/// <summary>The Billing service cannot be reached right now (timeout, errors or an open circuit). The caller may try again later. / El servicio de Facturación no responde ahora (timeout, errores o circuito abierto). Quien llama puede reintentar más tarde.</summary>
internal sealed class BillingUnavailableException : Exception
{
    public BillingUnavailableException()
        : base("The billing service is not available right now.")
    {
    }

    public BillingUnavailableException(string message)
        : base(message)
    {
    }

    public BillingUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Synchronous call from the monolith to the Billing service (UC-63). The HttpClient carries the standard resilience pipeline (timeouts, retries with backoff,
/// circuit breaker) configured in Program; whatever it gives up on becomes <see cref="BillingUnavailableException"/>, a 503 and not a 500.
/// Llamada sincrónica del monolito al servicio de Facturación (UC-63). El HttpClient lleva el pipeline estándar de resiliencia (timeouts, reintentos con backoff,
/// circuit breaker) configurado en Program; lo que se rinde se convierte en <see cref="BillingUnavailableException"/>, un 503 y no un 500.
/// </summary>
internal sealed class BillingClient(HttpClient http)
{
    /// <summary>UC-216: asks Billing to charge a rejected monthly fee again; null when there is no such fee. / UC-216: pide a Facturación cobrar de nuevo una cuota rechazada; null si no existe esa cuota.</summary>
    public async Task<bool?> RetryMonthlyAsync(Guid tenantId, Guid invoiceId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsync(new Uri($"api/v1/tenants/{tenantId}/invoices/monthly/{invoiceId}/retry", UriKind.Relative), null, cancellationToken).ConfigureAwait(false);
            return response.StatusCode switch
            {
                HttpStatusCode.NotFound => null,
                HttpStatusCode.Conflict => false,
                _ => response.EnsureSuccessStatusCode() is not null,
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutRejectedException or BrokenCircuitException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new BillingUnavailableException("The billing service is not available right now.", ex);
        }
    }

    /// <summary>UC-215: monthly fee invoices of a period ("yyyy-MM"). / UC-215: facturas de cuota mensual de un período («yyyy-MM»).</summary>
    public async Task<IReadOnlyList<MonthlyInvoiceDto>> ListMonthlyAsync(Guid tenantId, string period, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri($"api/v1/tenants/{tenantId}/invoices/monthly?period={Uri.EscapeDataString(period)}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<List<MonthlyInvoiceDto>>(cancellationToken).ConfigureAwait(false) ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutRejectedException or BrokenCircuitException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new BillingUnavailableException("The billing service is not available right now.", ex);
        }
    }

    public async Task<CreditNoteDto?> GetCreditNoteAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri($"api/v1/tenants/{tenantId}/credit-notes/by-booking/{bookingId}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<CreditNoteDto>(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutRejectedException or BrokenCircuitException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new BillingUnavailableException("The billing service is not available right now.", ex);
        }
    }

    public async Task<InvoiceDto?> GetInvoiceAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri($"api/v1/tenants/{tenantId}/invoices/by-booking/{bookingId}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<InvoiceDto>(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutRejectedException or BrokenCircuitException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new BillingUnavailableException("The billing service is not available right now.", ex);
        }
    }
}
