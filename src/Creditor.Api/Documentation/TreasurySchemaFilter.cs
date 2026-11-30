using Creditor.Application.Treasury;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Creditor.Api.Documentation;

public sealed class TreasurySchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type.Namespace != typeof(PostMovementRequest).Namespace || !context.Type.Name.EndsWith("Request")) return;
        if (schema.Properties.TryGetValue("amount", out var amount)) Amount(amount);
        if (schema.Properties.TryGetValue("budgetAmount", out var budget)) Amount(budget);
        if (schema.Properties.TryGetValue("currency", out var currency)) currency.Enum = [new OpenApiString("PEN"), new OpenApiString("USD")];
        if (schema.Properties.TryGetValue("name", out var name))
        { name.MinLength = 2; name.MaxLength = 160; schema.Required.Add("name"); }
        if (context.Type == typeof(CreatePartyRequest))
        {
            schema.Required.Add("type"); schema.Properties["type"].Enum = [new OpenApiString("person"), new OpenApiString("company")];
        }
        if (context.Type == typeof(CreateProjectRequest)) schema.Required.UnionWith(["ownerId", "responsibleId", "currency"]);
        if (context.Type == typeof(CreateCashAccountRequest))
        {
            schema.Required.UnionWith(["currency", "holderId", "kind"]);
            schema.Properties["kind"].Enum = [new OpenApiString("bank"), new OpenApiString("cash")];
            schema.Properties["ending"].MaxLength = 4; schema.Properties["ending"].Pattern = "^[0-9]{0,4}$";
        }
        if (context.Type == typeof(AllocationRequest)) schema.Required.UnionWith(["ownerId", "responsibleId", "amount"]);
        if (schema.Properties.TryGetValue("requestId", out var request))
        {
            schema.Required.Add("requestId"); request.Description = "Nonempty UUID unique per business and command. Reuse it only for an identical retry.";
        }
        if (schema.Properties.TryGetValue("allocations", out var allocations))
        { allocations.MaxItems = 100; if (context.Type == typeof(AppendAllocationsRequest)) { allocations.MinItems = 1; schema.Required.Add("allocations"); } }
        if (context.Type == typeof(PostMovementRequest))
        {
            schema.Required.UnionWith(["direction", "kind", "amount", "bookedOn", "reference", "description", "counterpartyId"]);
            schema.Properties["reference"].MinLength = 2; schema.Properties["reference"].MaxLength = 80;
            schema.Properties["description"].MinLength = 2; schema.Properties["description"].MaxLength = 200;
            schema.Properties["direction"].Enum = [new OpenApiString("in"), new OpenApiString("out")];
            schema.Properties["bookedOn"].Description = "Manual business date from 2000-01-01 through today, no later than 2100-12-31.";
            schema.Properties["kind"].Enum = new[] { "income", "expense", "thirdParty", "reimbursement", "loan", "opening", "unclassified", "collection" }
                .Select(value => (IOpenApiAny)new OpenApiString(value)).ToList();
        }
    }
    private static void Amount(OpenApiSchema schema) { schema.Minimum = 0.01m; schema.Maximum = 9_999_999.99m; schema.MultipleOf = 0.01m; }
}
