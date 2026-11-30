using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using Infrastructure.ViewModel;

namespace FreeBook.Tests;

public class SubscriberValidationTests
{
    [Theory]
    [InlineData("Amr")]
    [InlineData("Ali")]
    public void NewSubscriber_RejectsNamesShorterThanFiveCharacters(string firstName)
    {
        var model = ValidSubscriber();
        model.FirstName = firstName;

        var results = Validate(model);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(NewSubscriber.FirstName)));
    }

    [Fact]
    public void NewSubscriber_RejectsShortLongAndNonDigitMobileNumbers()
    {
        foreach (var mobileNumber in new[] { "1234567", "123456789", "12a45678" })
        {
            var model = ValidSubscriber();
            model.MobileNumber = mobileNumber;

            var results = Validate(model);

            Assert.Contains(results, r => r.MemberNames.Contains(nameof(NewSubscriber.MobileNumber)));
        }
    }

    [Fact]
    public void NewSubscriber_AcceptsFiveCharacterNamesAndEightDigitMobileNumber()
    {
        var model = ValidSubscriber();
        model.FirstName = "Ahmed";
        model.LastName = "Hassan";
        model.MobileNumber = "01234567";

        Assert.Empty(Validate(model));
    }

    [Theory]
    [InlineData(
        "en",
        "This field must be at least 5 characters",
        "Mobile number must be exactly 8 digits")]
    [InlineData(
        "ar",
        "يجب الايقل هدا الحقل عن خمسة حروف",
        "يجب ادخال رقم الموبايل مكون من 8 أرقام")]
    public void NewSubscriber_UsesLocalizedValidationMessages(
        string culture,
        string expectedNameMessage,
        string expectedMobileMessage)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var model = ValidSubscriber();
            model.FirstName = "Amr";
            model.MobileNumber = "123";

            var results = Validate(model);

            Assert.Contains(results, r =>
                r.MemberNames.Contains(nameof(NewSubscriber.FirstName)) &&
                r.ErrorMessage == expectedNameMessage);
            Assert.Contains(results, r =>
                r.MemberNames.Contains(nameof(NewSubscriber.MobileNumber)) &&
                r.ErrorMessage == expectedMobileMessage);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    private static NewSubscriber ValidSubscriber() => new()
    {
        FirstName = "Ahmed",
        LastName = "Hassan",
        NationalId = "12345678901",
        MobileNumber = "01234567",
        Email = "subscriber@test.local",
        AreaId = Guid.NewGuid(),
        GovernorateId = Guid.NewGuid(),
        DateOfBirth = new DateTime(1990, 1, 1)
    };

    private static List<ValidationResult> Validate(NewSubscriber model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            results,
            validateAllProperties: true);
        return results;
    }
}
