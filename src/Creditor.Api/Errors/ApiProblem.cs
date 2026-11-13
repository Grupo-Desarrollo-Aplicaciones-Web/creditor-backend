using System.Diagnostics;
using Creditor.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Creditor.Api.Errors;

/// <summary>Produces consistent English/Spanish errors without exposing exception internals.</summary>
public static class ApiProblem
{
    private static readonly Dictionary<string, (string English, string Spanish)> Messages = new()
    {
        ["duplicate_movement_reference"] = ("This account already has a movement with that reference.", "La cuenta ya tiene un movimiento con esa referencia."),
        ["idempotency_conflict"] = ("This request identity has already been used. Reload before retrying; use the same identity only for the same command.", "El identificador de solicitud ya se utilizó. Actualiza antes de reintentar y reutiliza el identificador solo para la misma operación."),
        ["unauthorized"] = ("A valid bearer token is required.", "Se requiere un token de acceso válido."),
        ["forbidden"] = ("Your account cannot perform this action.", "Tu cuenta no tiene permiso para realizar esta acción."),
        ["invalid_credentials"] = ("Invalid credentials or temporarily locked account.", "Credenciales inválidas o cuenta bloqueada temporalmente."),
        ["validation_failed"] = ("Review the submitted fields.", "Revisa los campos enviados."),
        ["invalid_user"] = ("The account data does not meet the requirements.", "Los datos de la cuenta no cumplen los requisitos."),
        ["duplicate_email"] = ("An account with this email already exists.", "Ya existe una cuenta con ese correo."),
        ["registration_conflict"] = ("The account could not be created because of a data conflict.", "No se pudo crear la cuenta por un conflicto de datos."),
        ["invalid_role"] = ("Choose FinanceAdmin or Viewer.", "Selecciona FinanceAdmin o Viewer."),
        ["invalid_currency"] = ("Only PEN and USD are supported.", "Solo se admiten PEN y USD."),
        ["exchange_rate_unavailable"] = ("The reference exchange rate is temporarily unavailable.", "El tipo de cambio referencial no está disponible temporalmente."),
        ["concurrent_update"] = ("The record changed. Reload it before trying again.", "El registro cambió. Actualízalo antes de volver a intentarlo."),
        ["rate_limited"] = ("Too many attempts. Please try again later.", "Demasiados intentos. Vuelve a intentarlo más tarde."),
        ["not_found"] = ("The requested resource was not found.", "No se encontró el recurso solicitado."),
        ["resource_not_found"] = ("The requested resource was not found.", "No se encontró el recurso solicitado."),
        ["duplicate_reference"] = ("This supplier already has a purchase with that reference.", "El proveedor ya tiene una compra con esa referencia."),
        ["export_limit_exceeded"] = ("Narrow the filters to export at most 10000 purchases.", "Ajusta los filtros para exportar como máximo 10000 compras."),
        ["attachment_already_exists"] = ("A receipt or voucher is already attached to this record.", "Este registro ya tiene un comprobante o voucher adjunto."),
        ["attachment_too_large"] = ("The attachment must not exceed 2 MiB.", "El archivo adjunto no puede superar 2 MiB."),
        ["unsupported_attachment"] = ("Upload a PDF, PNG or JPEG with matching contents and file extension.", "Adjunta un PDF, PNG o JPEG cuyo contenido coincida con su extensión."),
        ["attachment_storage_unavailable"] = ("The attachment storage is temporarily unavailable.", "El almacenamiento de archivos no está disponible temporalmente."),
        ["internal_error"] = ("An unexpected error occurred.", "Ocurrió un error inesperado.")
    };

    private static readonly Dictionary<string, string> SpanishFields = new()
    {
        ["Enter a loan name between 2 and 120 characters."] = "Ingresa un nombre del préstamo entre 2 y 120 caracteres.",
        ["Enter a rate from 0 to 100 with at most two decimal places."] = "Ingresa una tasa entre 0 y 100 con un máximo de dos decimales.",
        ["Enter between 1 and 60 monthly installments."] = "Ingresa entre 1 y 60 cuotas mensuales.",
        ["Installment dates must be between 2000-01-01 and 2100-12-31."] = "Los vencimientos deben estar entre 2000-01-01 y 2100-12-31.",
        ["The sum of scheduled installments must cover the principal."] = "La suma de las cuotas debe cubrir el capital.",
        ["Each installment must be positive, have at most two decimals and not exceed 9999999.99."] = "Cada cuota debe ser positiva, tener hasta dos decimales y no superar 9999999.99.",
        ["A valid identifier is required."] = "Se requiere un identificador válido.",
        ["Choose person or company."] = "Selecciona persona o empresa.",
        ["Choose bank or cash."] = "Selecciona cuenta bancaria o efectivo.",
        ["Use at most four digits; do not submit a full bank account number."] = "Ingresa hasta cuatro dígitos; no envíes el número completo de una cuenta bancaria.",
        ["Choose in or out."] = "Selecciona entrada o salida.",
        ["Choose a supported manual movement kind."] = "Selecciona un tipo de movimiento manual admitido.",
        ["Direction does not match the movement kind."] = "La entrada o salida no coincide con el tipo de movimiento.",
        ["Movement date must be between 2000-01-01 and today's business date."] = "La fecha del movimiento debe estar entre 2000-01-01 y la fecha de hoy del negocio.",
        ["Movement currency must match the account currency."] = "La moneda del movimiento debe coincidir con la cuenta.",
        ["An opening balance must be the first movement of the account."] = "El saldo inicial debe ser el primer movimiento de la cuenta.",
        ["Submit at least one allocation."] = "Ingresa al menos una asignación.",
        ["Submit at most 100 allocations per command."] = "Ingresa como máximo 100 asignaciones por operación.",
        ["Submit at most 100 valid allocation records."] = "Ingresa como máximo 100 asignaciones válidas.",
        ["Allocations cannot exceed the movement's unassigned amount."] = "Las asignaciones no pueden superar el importe del movimiento que queda por asignar.",
        ["The account has insufficient recorded cash."] = "La cuenta no tiene suficiente dinero registrado.",
        ["The account balance cannot exceed 9999999.99."] = "El saldo de la cuenta no puede superar 9999999.99.",
        ["The economic owner has insufficient funds in this account."] = "El dueño económico no tiene fondos suficientes en esta cuenta.",
        ["The unassigned cash is insufficient; specify the economic owner's funds being spent."] = "No queda suficiente dinero sin asignar; indica a qué dueño pertenece el dinero que se está gastando.",
        ["Enter between 2 and 80 characters without control characters."] = "Ingresa entre 2 y 80 caracteres sin caracteres de control.",
        ["Enter between 2 and 160 characters without control characters."] = "Ingresa entre 2 y 160 caracteres sin caracteres de control.",
        ["Enter between 2 and 200 characters without control characters."] = "Ingresa entre 2 y 200 caracteres sin caracteres de control.",
        ["A valid value is required."] = "Se requiere un valor válido.",
        ["Name must contain between 2 and 160 characters."] = "El nombre debe tener entre 2 y 160 caracteres.",
        ["Enter a valid email address of at most 254 characters."] = "Ingresa un correo válido de hasta 254 caracteres.",
        ["Tax identifier cannot exceed 32 characters."] = "El identificador tributario no puede superar 32 caracteres.",
        ["Phone cannot exceed 30 characters."] = "El teléfono no puede superar 30 caracteres.",
        ["Select a supplier."] = "Selecciona un proveedor.",
        ["Reference must contain between 2 and 80 characters."] = "La referencia debe tener entre 2 y 80 caracteres.",
        ["Description must contain between 3 and 200 characters."] = "La descripción debe tener entre 3 y 200 caracteres.",
        ["Currency must be PEN or USD."] = "La moneda debe ser PEN o USD.",
        ["Amount must be positive, have at most two decimals and not exceed 9999999.99."] = "El importe debe ser positivo, tener hasta dos decimales y no superar 9999999.99.",
        ["Purchase date must be between 2000-01-01 and today."] = "La fecha de compra debe estar entre 2000-01-01 y hoy.",
        ["Due date must be between the purchase date and 2100-12-31."] = "El vencimiento debe estar entre la fecha de compra y 2100-12-31.",
        ["Payment cannot exceed the remaining balance."] = "El abono no puede superar el saldo pendiente.",
        ["Payment date must be between the purchase date and today."] = "La fecha del abono debe estar entre la fecha de compra y hoy.",
        ["Note cannot exceed 200 characters."] = "La nota no puede superar 200 caracteres.",
        ["Payment currency must match the purchase currency."] = "La moneda del abono debe coincidir con la compra.",
        ["Status must be pending, dueSoon, overdue or settled."] = "El estado debe ser pending, dueSoon, overdue o settled.",
        ["The end date cannot precede the start date."] = "La fecha final no puede ser anterior a la inicial.",
        ["Search text cannot exceed 200 characters."] = "La búsqueda no puede superar 200 caracteres.",
        ["Page must be positive and pageSize must be between 1 and 100."] = "La página debe ser positiva y pageSize debe estar entre 1 y 100.",
        ["Narrow the filters to export at most 10000 purchases."] = "Ajusta los filtros para exportar como máximo 10000 compras."
    };

    public static ProblemDetails Create(HttpContext context, int status, string code, Dictionary<string, string[]>? errors = null)
    {
        var spanish = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";
        var detail = Messages.TryGetValue(code, out var message)
            ? spanish ? message.Spanish : message.English
            : spanish ? "No se pudo completar la operación. Revisa los datos e inténtalo otra vez."
                : "The operation could not be completed. Review the data and try again.";
        var problem = new ProblemDetails
        {
            Status = status, Title = status switch
            {
                400 or 422 => spanish ? "Datos inválidos" : "Invalid data",
                401 => spanish ? "No autenticado" : "Unauthorized",
                403 => spanish ? "Acceso denegado" : "Forbidden",
                404 => spanish ? "No encontrado" : "Not found",
                409 => spanish ? "Conflicto" : "Conflict",
                413 => spanish ? "Archivo demasiado grande" : "Payload too large",
                429 => spanish ? "Demasiadas solicitudes" : "Too many requests",
                503 => spanish ? "Servicio no disponible" : "Service unavailable",
                _ => spanish ? "Error del servidor" : "Server error"
            },
            Detail = detail, Instance = context.Request.Path
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        if (errors is not null) problem.Extensions["errors"] = spanish
            ? errors.ToDictionary(entry => entry.Key, entry => entry.Value.Select(value =>
                SpanishFields.GetValueOrDefault(value, "El valor no cumple los requisitos del campo.")).ToArray())
            : errors;
        return problem;
    }

    public static async Task WriteAsync(HttpContext context, int status, string code)
    {
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(Create(context, status, code), options: null,
            contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}

public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            var (status, code, errors) = exception switch
            {
                ApiException expected => (expected.StatusCode, expected.Code, expected.Errors),
                Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException => (409, "concurrent_update", null),
                BadHttpRequestException { StatusCode: 413 } => (413, "attachment_too_large", null),
                BadHttpRequestException => (400, "validation_failed", null),
                _ => (500, "internal_error", (Dictionary<string, string[]>?)null)
            };
            if (status >= 500) logger.LogError(exception, "Request failed; trace {TraceId}", context.TraceIdentifier);
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(ApiProblem.Create(context, status, code, errors), options: null,
                contentType: "application/problem+json", cancellationToken: context.RequestAborted);
        }
    }
}
