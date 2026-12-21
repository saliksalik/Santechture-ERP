using System.Globalization;
using System.Text.Json;
using Santechture.Modules.Workflow.Contracts;

namespace Santechture.Modules.Workflow.Services;

public static class WorkflowConditions
{
    public static List<WorkflowStepDefinition> NextSteps(IReadOnlyList<WorkflowStepDefinition> steps, JsonElement payload, int afterOrder)
    {
        foreach (var order in steps.Select(s => s.Order).Where(o => o > afterOrder).Distinct().Order())
        {
            var matching = steps.Where(s => s.Order == order && Matches(s.Condition, payload)).ToList();
            if (matching.Count > 0)
            {
                return matching;
            }
        }

        return [];
    }

    public static bool Matches(WorkflowCondition? condition, JsonElement payload)
    {
        if (condition is null)
        {
            return true;
        }

        if (!payload.TryGetProperty(condition.Field, out var field))
        {
            return false;
        }

        var actual = field.ValueKind == JsonValueKind.String ? field.GetString() ?? string.Empty : field.GetRawText();
        if (decimal.TryParse(actual, NumberStyles.Number, CultureInfo.InvariantCulture, out var actualNumber)
            && decimal.TryParse(condition.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var expectedNumber))
        {
            return condition.Operator switch
            {
                "eq" => actualNumber == expectedNumber,
                "ne" => actualNumber != expectedNumber,
                "gt" => actualNumber > expectedNumber,
                "gte" => actualNumber >= expectedNumber,
                "lt" => actualNumber < expectedNumber,
                "lte" => actualNumber <= expectedNumber,
                _ => false
            };
        }

        return condition.Operator switch
        {
            "eq" => string.Equals(actual, condition.Value, StringComparison.OrdinalIgnoreCase),
            "ne" => !string.Equals(actual, condition.Value, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
