using Creditor.Application.Loans;
using Creditor.Domain.AccountsPayable;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Creditor.Api.Documentation;

public sealed class LoanSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type != typeof(RegisterLoanRequest)) return;
        schema.Required.UnionWith(["name", "currency", "principal", "firstDueOn", "installments"]);
        schema.Properties["name"].MinLength = 2;
        schema.Properties["name"].MaxLength = 120;
        schema.Properties["currency"].Enum = [new OpenApiString("PEN"), new OpenApiString("USD")];
        MoneyLimits(schema.Properties["principal"]);
        schema.Properties["annualRate"].Minimum = 0m;
        schema.Properties["annualRate"].Maximum = 100m;
        schema.Properties["annualRate"].MultipleOf = 0.01m;
        schema.Properties["annualRate"].Description = "Optional descriptive annual percentage; does not calculate amortization.";
        schema.Properties["firstDueOn"].Description = "First monthly due date, from 2000-01-01. All installments must fall on or before 2100-12-31. Month-end anchoring is retained.";
        var installments = schema.Properties["installments"];
        installments.MinItems = 1;
        installments.MaxItems = 60;
        installments.Description = "Explicit agreed monthly amounts. Their sum must cover principal. No installment-payment state is recorded.";
        MoneyLimits(installments.Items);
        schema.Example = new OpenApiObject
        {
            ["name"] = new OpenApiString("Demo equipment financing"),
            ["currency"] = new OpenApiString("PEN"),
            ["principal"] = new OpenApiDouble(900),
            ["annualRate"] = new OpenApiDouble(8.5),
            ["firstDueOn"] = new OpenApiString("2030-01-31"),
            ["installments"] = new OpenApiArray { new OpenApiDouble(300), new OpenApiDouble(305), new OpenApiDouble(310) }
        };
    }
    private static void MoneyLimits(OpenApiSchema property)
    {
        property.Minimum = .01m;
        property.Maximum = Money.MaximumAmount;
        property.MultipleOf = .01m;
    }
}
