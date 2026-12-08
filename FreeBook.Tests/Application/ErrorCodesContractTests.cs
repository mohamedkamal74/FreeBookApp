using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Infrastructure.Common;

namespace FreeBook.Tests;

/// <summary>
/// Guards the shared error-code vocabulary. Duplicate or malformed values are easy
/// to introduce by copy/paste and are invisible at runtime because callers only
/// compare strings, so the contract is asserted here instead.
/// </summary>
public class ErrorCodesContractTests
{
    private static readonly Regex UpperSnakeCase = new("^[A-Z][A-Z0-9_]*$");

    private static FieldInfo[] Constants => typeof(ErrorCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
        .Where(info => info.IsLiteral && !info.IsInitOnly && info.FieldType == typeof(string))
        .ToArray();

    [Fact]
    public void ConstantsAreDiscovered()
    {
        Assert.NotEmpty(Constants);
    }

    [Fact]
    public void EveryCodeIsUnique()
    {
        var duplicates = Constants
            .GroupBy(info => (string)info.GetRawConstantValue()!)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(f => f.Name))}")
            .ToArray();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void EveryCodeUsesUpperSnakeCase()
    {
        var invalid = Constants
            .Select(info => (string)info.GetRawConstantValue()!)
            .Where(value => !UpperSnakeCase.IsMatch(value))
            .ToArray();

        Assert.Empty(invalid);
    }

    [Theory]
    [InlineData("NotFound", "NOT_FOUND")]
    [InlineData("SaveError", "SAVE_ERROR")]
    [InlineData("FindError", "FIND_ERROR")]
    [InlineData("SubscriberNotLinked", "SUBSCRIBER_NOT_LINKED")]
    [InlineData("SubscriberUnlinked", "SUBSCRIBER_UNLINKED")]
    [InlineData("StaleRequest", "STALE_REQUEST")]
    [InlineData("RulePrefix", "RULE_")]
    public void WireValuesStayStable(string fieldName, string expected)
    {
        var constant = typeof(ErrorCodes).GetField(fieldName, BindingFlags.Public | BindingFlags.Static);

        Assert.NotNull(constant);
        Assert.Equal(expected, constant!.GetRawConstantValue());
    }

    [Fact]
    public void SignedInAndUnlinkedSubscriberCodesStayDistinct()
    {
        Assert.NotEqual(ErrorCodes.SubscriberNotLinked, ErrorCodes.SubscriberUnlinked);
    }

    [Fact]
    public void EveryRentalRuleRoundTripsThroughThePrefix()
    {
        foreach (var name in Enum.GetNames<RentalRuleError>())
        {
            var code = ErrorCodes.RulePrefix + name;
            var ruleName = code[ErrorCodes.RulePrefix.Length..];

            Assert.True(
                Enum.TryParse<RentalRuleError>(ruleName, out var parsed),
                $"{name} does not round-trip through {ErrorCodes.RulePrefix}");
            Assert.Equal(name, parsed.ToString());
        }
    }
}
