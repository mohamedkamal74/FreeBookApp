using System;
using System.Collections.Generic;
using System.Linq;
using System.Resources;
using Domin.Entity;
using FreeBook.Resources;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Microsoft.Extensions.Localization;

namespace FreeBook.Tests;

/// <summary>
/// Locks the error-code to message-key mapping. A wrong key is invisible at runtime
/// because the localizer falls back to returning the key itself, so these tests are
/// the only guard against a silent typo in the mapper.
/// </summary>
public class ErrorMessageLocalizerTests
{
    private const string RentalFallback = "msgRentalCreateFailed";

    private static readonly ResourceManager Resources = new(
        "FreeBook.Resources.ResourceWeb",
        typeof(ResourceWeb).Assembly);

    [Theory]
    [InlineData(ErrorCodes.UserRequired, "msgOrderNotLinked")]
    [InlineData(ErrorCodes.SubscriberNotLinked, "msgOrderNotLinked")]
    [InlineData(ErrorCodes.BookNotFound, "msgOrderBookNotFound")]
    [InlineData(ErrorCodes.CopyUnavailable, "msgRentalCopyUnavailable")]
    [InlineData(ErrorCodes.DuplicatePending, "msgRentalRequestDuplicate")]
    [InlineData(ErrorCodes.StaleRequest, "msgRentalStaleRequest")]
    [InlineData(ErrorCodes.CopyChanged, "msgRentalCopyChanged")]
    [InlineData(ErrorCodes.BookUnavailable, "msgRentalBookUnavailable")]
    [InlineData(ErrorCodes.SubscriberUnlinked, "msgRentalSubscriberUnlinked")]
    [InlineData(ErrorCodes.Forbidden, "msgOrderRequestNotFound")]
    [InlineData(ErrorCodes.NotFound, "msgOrderRequestNotFound")]
    [InlineData(ErrorCodes.InvalidRequest, "msgOrderRequestNotFound")]
    [InlineData(ErrorCodes.InvalidStatus, "msgOrderRequestNotPending")]
    [InlineData("UNKNOWN_CODE", "msgOrderFailed")]
    [InlineData(null, "msgOrderFailed")]
    public void MemberRequest_MapsCode(string? code, string expectedKey)
    {
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.MemberRequest(code));
    }

    [Theory]
    [InlineData(ErrorCodes.NotFound, "msgRentalRequestNotFound")]
    [InlineData(ErrorCodes.InvalidRequest, "msgRentalRequestNotFound")]
    [InlineData(ErrorCodes.InvalidStatus, "msgRentalRequestNotFound")]
    [InlineData(ErrorCodes.RequestSelectCopy, "msgRentalRequestSelectCopy")]
    [InlineData(ErrorCodes.CopyBookMismatch, "msgRentalCopyUnavailable")]
    [InlineData(ErrorCodes.CopyUnavailable, "msgRentalCopyUnavailable")]
    [InlineData(ErrorCodes.CopyChanged, "msgRentalCopyChanged")]
    [InlineData(ErrorCodes.StaleRequest, "msgRentalStaleRequest")]
    [InlineData(ErrorCodes.BookUnavailable, "msgRentalBookUnavailable")]
    [InlineData(ErrorCodes.SubscriberUnlinked, "msgRentalSubscriberUnlinked")]
    [InlineData(ErrorCodes.SubscriberNotFound, "msgRentalSubscriberUnlinked")]
    [InlineData(ErrorCodes.ActiveCopies, "msgRentalActiveCopies")]
    [InlineData(ErrorCodes.DuplicatePending, "msgRentalRequestDuplicate")]
    [InlineData(ErrorCodes.SubscriberRequired, "msgRentalSelectSubscriber")]
    [InlineData(ErrorCodes.SubscriberUnavailable, "msgRentalSubscriberUnavailable")]
    [InlineData(ErrorCodes.CopiesLoadFailed, "msgRentalCopiesLoadFailed")]
    [InlineData("UNKNOWN_CODE", "msgRentalRequestApproveFailed")]
    [InlineData(null, "msgRentalRequestApproveFailed")]
    public void AdminRequest_MapsCode(string? code, string expectedKey)
    {
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.AdminRequest(code));
    }

    [Theory]
    [InlineData(ErrorCodes.SubscriberRequired, "msgRentalSelectSubscriber")]
    [InlineData(ErrorCodes.SubscriberUnavailable, "msgRentalSubscriberUnavailable")]
    [InlineData(ErrorCodes.CopiesLoadFailed, "msgRentalCopiesLoadFailed")]
    [InlineData(ErrorCodes.InvalidCopy, "msgRentalInvalidCopy")]
    [InlineData(ErrorCodes.CopyNotFound, "msgRentalInvalidCopy")]
    [InlineData(ErrorCodes.AlreadyReturned, "msgRentalCopyAlreadyReturned")]
    [InlineData(ErrorCodes.CopyChanged, "msgRentalCopyChanged")]
    [InlineData(ErrorCodes.StaleRequest, "msgRentalStaleRequest")]
    [InlineData(ErrorCodes.BookUnavailable, "msgRentalBookUnavailable")]
    [InlineData(ErrorCodes.SubscriberUnlinked, "msgRentalSubscriberUnlinked")]
    [InlineData(ErrorCodes.SubscriberNotFound, "msgRentalSubscriberUnlinked")]
    [InlineData(ErrorCodes.ActiveCopies, "msgRentalActiveCopies")]
    [InlineData(ErrorCodes.MaxDurationReached, "msgRentalMaxDurationReached")]
    [InlineData(ErrorCodes.InvalidEndDate, "msgRentalEndDateInvalid")]
    [InlineData(ErrorCodes.InvalidDateFormat, "msgOrderInvalidDate")]
    [InlineData(ErrorCodes.Overdue, "msgRentalOverdue")]
    [InlineData(ErrorCodes.NoPenalty, "msgRentalNoPenalty")]
    [InlineData(ErrorCodes.NotFound, "msgRentalNotFound")]
    [InlineData(ErrorCodes.Forbidden, "msgRentalNotFound")]
    [InlineData(ErrorCodes.UserRequired, "msgOrderNotLinked")]
    public void Action_MapsCode(string? code, string expectedKey)
    {
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.Action(code, RentalFallback));
    }

    [Fact]
    public void Action_UsesCallerFallbackForUnmappedCodes()
    {
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(RentalFallback, messages.Action("UNKNOWN_CODE", RentalFallback));
        Assert.Equal(RentalFallback, messages.Action(null, RentalFallback));
        Assert.Equal("msgOrderFailed", messages.Action(null, "msgOrderFailed"));
    }

    [Fact]
    public void Rule_MapsEachRuleToItsMessageKey()
    {
        var cases = new (RentalRuleError Error, string ExpectedKey)[]
        {
            (RentalRuleError.SubscriberNotFound, "msgRentalSubscriberUnavailable"),
            (RentalRuleError.SubscriberBlacklisted, "msgRentalSubscriberUnavailable"),
            (RentalRuleError.NoActiveSubscription, "msgRentalNoActiveSubscription"),
            (RentalRuleError.NoCopiesSelected, "msgRentalSelectCopy"),
            (RentalRuleError.CopyUnavailable, "msgRentalCopyUnavailable"),
            (RentalRuleError.None, RentalFallback)
        };
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer());

        foreach (var (error, expectedKey) in cases)
            Assert.Equal(expectedKey, messages.Rule(error, RentalFallback));
    }

    [Fact]
    public void Rule_FormatsTheConfiguredLimits()
    {
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer(
            ("msgRentalMaxCopies", "up to {0}"),
            ("msgRentalMaxDuration", "max {0} days")));

        Assert.Equal(
            $"up to {(int)RentalsConfigurations.MaxAllowedCopies}",
            messages.Rule(RentalRuleError.TooManyCopies, RentalFallback));
        Assert.Equal(
            $"max {(int)RentalsConfigurations.MaxRentalDuration} days",
            messages.Rule(RentalRuleError.DurationExceeded, RentalFallback));
    }

    [Theory]
    [InlineData("RULE_NoCopiesSelected", "msgRentalSelectCopy")]
    [InlineData("RULE_SubscriberBlacklisted", "msgRentalSubscriberUnavailable")]
    [InlineData("RULE_NotARule", "msgOrderFailed")]
    [InlineData("RULE_", "msgOrderFailed")]
    [InlineData("rule_NoCopiesSelected", "msgOrderFailed")]
    public void MemberRequest_ParsesRulePrefix(string code, string expectedKey)
    {
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.MemberRequest(code));
    }

    [Fact]
    public void AdminRequest_ParsesRulePrefixWithItsOwnFallback()
    {
        var messages = new RentalErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal("msgRentalSelectCopy", messages.AdminRequest("RULE_NoCopiesSelected"));
        Assert.Equal("msgRentalRequestApproveFailed", messages.AdminRequest("RULE_NotARule"));
    }

    [Theory]
    [InlineData(ErrorCodes.InvalidSubscriber, "msgSubscriptionSubscriberMissing")]
    [InlineData(ErrorCodes.SubscriberNotFound, "msgSubscriptionSubscriberMissing")]
    [InlineData(ErrorCodes.InvalidDateRange, "msgSubscriptionInvalidDate")]
    [InlineData("UNKNOWN_CODE", "lbMsgNotSavedOk")]
    public void SubscriptionSave_MapsCode(string? code, string expectedKey)
    {
        var messages = new SubscriptionErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.Save(code, "lbMsgNotSavedOk"));
    }

    [Theory]
    [InlineData(ErrorCodes.SubscriberNotLinked, "msgOrderNotLinked")]
    [InlineData(ErrorCodes.StaleRequest, "msgSubscriptionRenewalConflict")]
    [InlineData("UNKNOWN_CODE", "msgSubscriptionRenewalFailed")]
    [InlineData(null, "msgSubscriptionRenewalFailed")]
    public void SubscriptionRenewal_MapsCode(string? code, string expectedKey)
    {
        var messages = new SubscriptionErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.Renewal(code));
    }

    [Fact]
    public void SubscriptionRenewalConfirmation_FormatsTheDayCount()
    {
        var messages = new SubscriptionErrorMessageLocalizer(new KeyLocalizer(
            ("msgSubscriptionRenewed", "renewed {0} days")));

        Assert.Equal("renewed 30 days", messages.RenewalConfirmation(30));
    }

    [Theory]
    [InlineData(ErrorCodes.UserAlreadyLinked, "msgSubscriberUserAlreadyLinked")]
    [InlineData(ErrorCodes.NationalIdDuplicate, "msgDuplicateNationalId")]
    [InlineData(ErrorCodes.UserNotEligible, "msgSubscriberUserInvalid")]
    [InlineData("UNKNOWN_CODE", "lbMsgNotSavedOk")]
    public void SubscriberSave_MapsCode(string? code, string expectedKey)
    {
        var messages = new SubscriberErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.Save(code, "lbMsgNotSavedOk"));
    }

    [Theory]
    [InlineData(ErrorCodes.InvalidBook, "lbMsgNotSavedOk")]
    [InlineData(ErrorCodes.CoverImageInvalid, "msgCoverImageInvalid")]
    [InlineData(ErrorCodes.CoverUploadFailed, "msgCoverImageUploadFailed")]
    [InlineData(ErrorCodes.DuplicateName, "lbMsgDuplicateName")]
    [InlineData("UNKNOWN_CODE", "lbMsgNotSavedOk")]
    public void BookSave_MapsCode(string? code, string expectedKey)
    {
        var messages = new BookErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.Save(code, "lbMsgNotSavedOk"));
    }

    [Theory]
    [InlineData(ErrorCodes.RoleNameRequired, "msgRoleNameRequired")]
    [InlineData(ErrorCodes.RoleNotFound, "lbNotUpdateMsgRole")]
    [InlineData(ErrorCodes.CannotRenameSystemRole, "msgCannotRenameSystemRole")]
    [InlineData(ErrorCodes.RoleNameDuplicate, "msgRoleNameDuplicate")]
    [InlineData(ErrorCodes.CannotDeleteSystemRole, "msgCannotDeleteSystemRole")]
    [InlineData(ErrorCodes.RoleInUse, "msgRoleInUse")]
    [InlineData("UNKNOWN_CODE", "lbNotUpdateMsgRole")]
    public void AccountRole_MapsCode(string? code, string expectedKey)
    {
        var messages = new AccountErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.Role(code, "lbNotUpdateMsgRole"));
    }

    [Theory]
    [InlineData(ErrorCodes.RoleNotFound, "msgRoleNotFound")]
    [InlineData(ErrorCodes.CannotChangeOwnAdminRole, "msgCannotChangeOwnAdminRole")]
    [InlineData(ErrorCodes.CannotRemoveLastAdminRole, "msgCannotRemoveLastAdminRole")]
    [InlineData(ErrorCodes.CannotDeactivateLastAdmin, "msgCannotDeactivateLastAdmin")]
    [InlineData(ErrorCodes.CoverImageInvalid, "msgCoverImageInvalid")]
    [InlineData("UNKNOWN_CODE", "lbMsgNotSavedOk")]
    public void AccountUserSave_MapsCode(string? code, string expectedKey)
    {
        var messages = new AccountErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.UserSave(code, "lbMsgNotSavedOk"));
    }

    [Theory]
    [InlineData(ErrorCodes.CannotDeleteSelf, "msgCannotDeleteSelf")]
    [InlineData(ErrorCodes.CannotDeleteLastAdmin, "msgCannotDeleteLastAdmin")]
    [InlineData("UNKNOWN_CODE", "lbMsgNotUpdatedOk")]
    public void AccountUserDelete_MapsCode(string? code, string expectedKey)
    {
        var messages = new AccountErrorMessageLocalizer(new KeyLocalizer());

        Assert.Equal(expectedKey, messages.UserDelete(code, "lbMsgNotUpdatedOk"));
    }

    [Fact]
    public void EveryReferencedKeyExistsInTheResourceFile()
    {
        var keys = new[]
        {
            // Rental
            "msgRentalSubscriberUnavailable", "msgRentalNoActiveSubscription",
            "msgRentalSelectCopy", "msgRentalMaxCopies", "msgRentalCopyUnavailable",
            "msgRentalMaxDuration", "msgOrderFailed", "msgOrderNotLinked",
            "msgOrderBookNotFound", "msgRentalRequestDuplicate", "msgRentalStaleRequest",
            "msgRentalCopyChanged", "msgRentalBookUnavailable", "msgRentalSubscriberUnlinked",
            "msgOrderRequestNotFound", "msgOrderRequestNotPending", "msgRentalCreateFailed",
            "msgRentalRequestNotFound", "msgRentalRequestSelectCopy", "msgRentalActiveCopies",
            "msgRentalSelectSubscriber", "msgRentalCopiesLoadFailed", "msgRentalInvalidCopy",
            "msgRentalCopyAlreadyReturned", "msgRentalMaxDurationReached",
            "msgRentalEndDateInvalid", "msgOrderInvalidDate", "msgRentalOverdue",
            "msgRentalNoPenalty", "msgRentalNotFound", "msgRentalRequestApproveFailed",
            // Subscription
            "msgSubscriptionSubscriberMissing", "msgSubscriptionInvalidDate",
            "msgSubscriptionRenewalConflict", "msgSubscriptionRenewalFailed",
            "msgSubscriptionRenewed",
            // Subscriber
            "msgSubscriberUserAlreadyLinked", "msgDuplicateNationalId",
            "msgSubscriberUserInvalid",
            // Book
            "lbMsgNotSavedOk", "msgCoverImageInvalid", "msgCoverImageUploadFailed",
            "lbMsgDuplicateName",
            // Account
            "msgRoleNameRequired", "lbNotUpdateMsgRole", "msgCannotRenameSystemRole",
            "msgRoleNameDuplicate", "msgCannotDeleteSystemRole", "msgRoleInUse",
            "msgRoleNotFound", "msgCannotChangeOwnAdminRole",
            "msgCannotRemoveLastAdminRole", "msgCannotDeactivateLastAdmin",
            "msgCannotDeleteSelf", "msgCannotDeleteLastAdmin"
        };

        var missing = keys.Where(key => Resources.GetString(key) is null).ToArray();

        Assert.Empty(missing);
    }

    private sealed class KeyLocalizer : IStringLocalizer<ResourceWeb>
    {
        private readonly Dictionary<string, string> _overrides;

        public KeyLocalizer(params (string Key, string Value)[] overrides) =>
            _overrides = overrides.ToDictionary(x => x.Key, x => x.Value);

        public LocalizedString this[string name] => new(
            name,
            _overrides.TryGetValue(name, out var value) ? value : name);

        public LocalizedString this[string name, params object[] arguments] =>
            new(name, _overrides.TryGetValue(name, out var value) ? value : name);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
            Array.Empty<LocalizedString>();
    }
}
