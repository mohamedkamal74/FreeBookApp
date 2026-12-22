using System;
using System.ComponentModel.DataAnnotations;
using Domin.Resources;

namespace Infrastructure.Common
{
    /// <summary>
    /// Rejects impossible birth dates. Members may be minors, so there is no minimum
    /// age check; only future dates and implausibly old dates (over 120 years) fail.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
    public sealed class ValidBirthDateAttribute : ValidationAttribute
    {
        public ValidBirthDateAttribute()
        {
            ErrorMessageResourceType = typeof(ResourceData);
            ErrorMessageResourceName = nameof(ResourceData.DateOfBirthInvalid);
        }

        public static bool IsValidDate(DateTime value)
        {
            var date = value.Date;
            var today = DateTime.UtcNow.Date;
            return date <= today && date >= today.AddYears(-120);
        }

        public override bool IsValid(object? value) =>
            value is not DateTime date || IsValidDate(date);
    }
}
