using System.Text.Json;
using System.Text.Json.Nodes;
using KustoMcp.Configuration;

namespace KustoMcp.Mcp;

public sealed class SchemaGenerator
{
    public JsonElement GenerateInputSchema(ToolConfig tool)
    {
        var properties = new JsonObject();
        var required = new JsonArray();

        var parameters = tool.Parameters.Count > 0
            ? tool.Parameters
            : BuildFallbackParameters(tool);

        foreach (var parameter in parameters)
        {
            var parameterSchema = new JsonObject
            {
                ["type"] = MapType(parameter.NormalizedType)
            };

            if (!string.IsNullOrWhiteSpace(parameter.Description))
            {
                parameterSchema["description"] = parameter.Description;
            }

            if (parameter.NormalizedType == "enum" && parameter.AllowedValues.Count > 0)
            {
                parameterSchema["enum"] = new JsonArray(parameter.AllowedValues
                    .Select(value => JsonValue.Create(value))
                    .ToArray());
            }

            if (parameter.Default is not null)
            {
                parameterSchema["default"] = JsonSerializer.SerializeToNode(parameter.Default);
            }

            properties[parameter.Name] = parameterSchema;
            if (parameter.Required)
            {
                required.Add(parameter.Name);
            }
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["additionalProperties"] = false
        };

        if (required.Count > 0)
        {
            schema["required"] = required;
        }

        return JsonSerializer.SerializeToElement(schema);
    }

    private static List<ParameterConfig> BuildFallbackParameters(ToolConfig tool)
    {
        if (tool.NormalizedType == "raw_query")
        {
            return
            [
                new ParameterConfig
                {
                    Name = "kqlQuery",
                    Type = "string",
                    Required = true,
                    Description = "KQL query to execute"
                }
            ];
        }

        if (tool.NormalizedType == "schema_inspect")
        {
            return
            [
                new ParameterConfig
                {
                    Name = "tableName",
                    Type = "string",
                    Required = true,
                    Description = "Table name"
                }
            ];
        }

        return [];
    }

    private static string MapType(string parameterType)
    {
        return parameterType switch
        {
            "int" => "integer",
            "long" => "integer",
            "double" => "number",
            "bool" => "boolean",
            "json" => "object",
            _ => "string"
        };
    }
}
