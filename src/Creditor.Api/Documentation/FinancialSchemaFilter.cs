using Creditor.Application.AccountsPayable;
using Creditor.Domain.AccountsPayable;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Creditor.Api.Documentation;

/// <summary>Describes the financial request constraints enforced by the domain.</summary>
public sealed class FinancialSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type != typeof(CreatePurchaseRequest) && context.Type != typeof(CreatePaymentRequest)) return;
        var amount = schema.Properties["amount"];
        amount.Minimum = 0.01m;
        amount.Maximum = Money.MaximumAmount;
        amount.MultipleOf = 0.01m;
        schema.Required.Add("amount");
        schema.Properties["currency"].Enum = [new OpenApiString("PEN"), new OpenApiString("USD")];
        if (context.Type == typeof(CreatePurchaseRequest))
        {
            schema.Required.UnionWith(["supplierId", "reference", "description", "currency", "purchasedOn", "dueOn"]);
            schema.Properties["reference"].MinLength = 2;
            schema.Properties["reference"].MaxLength = 80;
            schema.Properties["description"].MinLength = 3;
            schema.Properties["description"].MaxLength = 200;
            schema.Properties["purchasedOn"].Description = "Business date from 2000-01-01 through today (America/Lima by default).";
            schema.Properties["dueOn"].Description = "On or after purchasedOn, and no later than 2100-12-31.";
            schema.Example = new OpenApiObject
            {
                ["supplierId"] = new OpenApiString("00000000-0000-0000-0000-000000000001"),
                ["reference"] = new OpenApiString("F001-0042"), ["description"] = new OpenApiString("Wholesale inventory"),
                ["currency"] = new OpenApiString("PEN"), ["amount"] = new OpenApiDouble(100),
                ["purchasedOn"] = new OpenApiString("2026-10-01"), ["dueOn"] = new OpenApiString("2026-11-01")
            };
            schema.Properties["supplierId"].Description = "Replace the example identifier with a supplier created in the authenticated business.";
        }
        else
        {
            schema.Required.Add("paidOn");
            schema.Properties["paidOn"].Description = "From the purchase date through today's business date.";
            schema.Properties["note"].MaxLength = 200;
            schema.Properties["currency"].Description = "Optional; inherited from the purchase. If supplied, it must match.";
            schema.Example = new OpenApiObject
            {
                ["amount"] = new OpenApiDouble(30), ["paidOn"] = new OpenApiString("2026-10-02"),
                ["note"] = new OpenApiString("Bank transfer")
            };
        }
    }
}
