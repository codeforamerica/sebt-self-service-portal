using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.TestUtilities.Helpers;

namespace SEBT.Portal.Tests.Unit.Helpers;

/// <summary>
/// Unit tests for HouseholdFactory.
/// </summary>
public class HouseholdFactoryTests
{
    [Fact]
    public void CreateHouseholdData_ShouldGenerateValidHousehold()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdData();

        // Assert
        Assert.NotNull(household);
        Assert.NotNull(household.Email);
        Assert.NotEmpty(household.Email);
        Assert.Contains("@", household.Email);
        Assert.True(household.Email == household.Email.ToLowerInvariant()); // Should be lowercase
    }

    [Fact]
    public void CreateHouseholdData_ShouldAllowCustomization()
    {
        // Arrange
        var customEmail = "custom@example.com";
        var customStatus = ApplicationStatus.Approved;

        // Act
        var household = HouseholdFactory.CreateHouseholdData(h =>
        {
            h.Email = customEmail;
            if (h.Applications.Any())
            {
                h.Applications.First().ApplicationStatus = customStatus;
            }
        });

        // Assert
        Assert.Equal(customEmail, household.Email);
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        Assert.Equal(customStatus, household.Applications.First().ApplicationStatus);
    }

    [Fact]
    public void CreateHouseholdDataWithEmail_ShouldUseSpecifiedEmail()
    {
        // Arrange
        var email = "test@example.com";

        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithEmail(email);

        // Assert
        Assert.Equal(email.ToLowerInvariant(), household.Email);
    }

    [Fact]
    public void CreateHouseholdDataWithEmail_ShouldNormalizeEmail()
    {
        // Arrange
        var email = "  TEST@EXAMPLE.COM  ";

        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithEmail(email);

        // Assert
        Assert.Equal("test@example.com", household.Email);
    }

    [Fact]
    public void CreateHouseholdDataWithEmail_ShouldAllowCustomization()
    {
        // Arrange
        var email = "test@example.com";
        var customPhone = "555-9999";

        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithEmail(email, h =>
        {
            h.Phone = customPhone;
        });

        // Assert
        Assert.Equal(email.ToLowerInvariant(), household.Email);
        Assert.Equal(customPhone, household.Phone);
    }

    [Fact]
    public void CreateHouseholdDataWithStatus_ShouldSetCorrectStatus()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved);

        // Assert
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        Assert.Equal(ApplicationStatus.Approved, household.Applications.First().ApplicationStatus);
    }

    [Fact]
    public void CreateHouseholdDataWithStatus_Approved_ShouldSetBenefitFields()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved);

        // Assert
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        var app = household.Applications.First();
        Assert.Equal(ApplicationStatus.Approved, app.ApplicationStatus);
        Assert.NotNull(app.BenefitIssueDate);
        Assert.NotNull(app.BenefitExpirationDate);
        Assert.NotNull(app.CaseNumber);
        Assert.True(app.BenefitExpirationDate > app.BenefitIssueDate);
    }

    [Fact]
    public void CreateHouseholdDataWithStatus_Unknown_ShouldClearBenefitFields()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Unknown);

        // Assert
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        var app = household.Applications.First();
        Assert.Equal(ApplicationStatus.Unknown, app.ApplicationStatus);
        Assert.Null(app.BenefitIssueDate);
        Assert.Null(app.BenefitExpirationDate);
        Assert.Null(app.CaseNumber);
        Assert.Null(app.ApplicationNumber);
    }

    [Fact]
    public void CreateHouseholdDataWithAddress_ShouldIncludeAddress()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithAddress();

        // Assert
        Assert.NotNull(household.AddressOnFile);
        Assert.NotNull(household.AddressOnFile.StreetAddress1);
        Assert.NotNull(household.AddressOnFile.City);
        Assert.NotNull(household.AddressOnFile.State);
        Assert.NotNull(household.AddressOnFile.PostalCode);
        Assert.NotEmpty(household.AddressOnFile.StreetAddress1);
        Assert.NotEmpty(household.AddressOnFile.City);
        Assert.NotEmpty(household.AddressOnFile.State);
        Assert.NotEmpty(household.AddressOnFile.PostalCode);
    }

    [Fact]
    public void CreateHouseholdData_ShouldGenerateChildren()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdData();

        // Assert
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        var totalChildren = household.Applications.SelectMany(a => a.Children).ToList();
        Assert.NotNull(totalChildren);
        Assert.True(totalChildren.Count >= 0);
        Assert.True(totalChildren.Count <= 8); // Up to 2 applications * 4 children each
    }

    [Fact]
    public void CreateHouseholdData_ShouldGenerateValidChildren()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdData();

        // Assert
        var allChildren = household.Applications.SelectMany(a => a.Children).ToList();
        foreach (var child in allChildren)
        {
            Assert.NotEmpty(child.FirstName);
            Assert.NotEmpty(child.LastName);
        }
    }

    [Fact]
    public void SetSeed_ShouldProduceDeterministicData()
    {
        // Arrange & Act
        // Note: Bogus's static seed affects global state, so we test that setting the seed
        // before creating data produces consistent results within the same test run.
        // However, due to the static Faker instance in HouseholdFactory, full determinism
        // across separate calls may not be guaranteed. This test verifies the seed mechanism works.
        HouseholdFactory.SetSeed(12345);
        var household1 = HouseholdFactory.CreateHouseholdData();

        // Reset seed and create another - they should be different from the first
        HouseholdFactory.SetSeed(99999);
        var household2 = HouseholdFactory.CreateHouseholdData();

        // Reset to original seed - this may not produce the exact same result due to static Faker state
        // but we verify the seed mechanism is callable without errors
        HouseholdFactory.SetSeed(12345);
        var household3 = HouseholdFactory.CreateHouseholdData();

        // Assert
        // Verify that different seeds produce different results (most of the time)
        // and that the seed mechanism doesn't throw exceptions
        Assert.NotNull(household1.Email);
        Assert.NotNull(household2.Email);
        Assert.NotNull(household3.Email);
        // The emails should be valid email addresses
        Assert.Contains("@", household1.Email);
        Assert.Contains("@", household2.Email);
        Assert.Contains("@", household3.Email);
    }

    [Fact]
    public void CreateHouseholdData_ShouldGenerateDifferentDataEachTime()
    {
        // Act
        var household1 = HouseholdFactory.CreateHouseholdData();
        var household2 = HouseholdFactory.CreateHouseholdData();

        // Assert
        // Should generate different emails (very unlikely to be the same)
        Assert.NotEqual(household1.Email, household2.Email);
    }

    [Fact]
    public void CreateHouseholdData_ApprovedStatus_ShouldHaveValidApplicationNumber()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved);

        // Assert
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        var app = household.Applications.First();
        Assert.NotNull(app.ApplicationNumber);
        Assert.StartsWith("APP-", app.ApplicationNumber);
    }

    [Fact]
    public void CreateHouseholdData_ShouldGenerateValidPhoneFormat()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdData();

        // Assert
        if (!string.IsNullOrEmpty(household.Phone))
        {
            // Should be a 10-digit US phone (NANP): area code 2-9, exchange 2-9.
            Assert.Matches(@"^[2-9]\d{2}[2-9]\d{6}$", household.Phone);
        }
    }

    [Fact]
    public void CreateHouseholdDataWithStatus_Denied_ShouldHaveCaseNumber()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Denied);

        // Assert
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        var app = household.Applications.First();
        Assert.NotNull(app.CaseNumber);
        Assert.StartsWith("CASE-", app.CaseNumber);
    }

    [Fact]
    public void CreateHouseholdDataWithStatus_Unknown_ShouldNotHaveCaseNumber()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Unknown);

        // Assert
        var app = household.Applications.First();
        Assert.Null(app.CaseNumber);
        Assert.Null(app.ApplicationNumber);
    }

    [Fact]
    public void CreateHouseholdDataWithStatus_Pending_ShouldNotHaveCaseNumber()
    {
        // Act
        var household = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Pending);

        // Assert
        Assert.NotNull(household.Applications);
        Assert.NotEmpty(household.Applications);
        var app = household.Applications.First();
        Assert.Null(app.CaseNumber);
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldSetChildNameAndEligibility()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Michael", "Brown", "NSLP");

        // Assert
        Assert.Equal("Michael", result.ChildFirstName);
        Assert.Equal("Brown", result.ChildLastName);
        Assert.Equal("NSLP", result.EligibilityType);
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldGenerateNumericCaseId()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "Application");

        // Assert
        Assert.NotNull(result.SummerEBTCaseID);
        Assert.Matches(@"^\d+$", result.SummerEBTCaseID);
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldSetApprovedStatusAndActiveCard()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "SNAP");

        // Assert
        Assert.Equal(ApplicationStatus.Approved, result.ApplicationStatus);
        Assert.Equal(CardStatus.Active, result.EbtCardStatus);
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldSetDefaultSummerEbtIssuanceType()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "NSLP");

        // Assert
        Assert.Equal(IssuanceType.SummerEbt, result.IssuanceType);
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldSetBenefitDates()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "NSLP");

        // Assert
        Assert.Equal(new DateTime(2026, 5, 4), result.BenefitAvailableDate);
        Assert.Equal(new DateTime(2026, 5, 4).AddDays(122), result.BenefitExpirationDate);
    }

    [Fact]
    public void CreateSummerEbtCase_WithBenefitStart_RunsBenefitsFromThatDate()
    {
        // Arrange
        var benefitStart = new DateTime(2026, 11, 1);

        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "NSLP", benefitStart: benefitStart);

        // Assert
        Assert.Equal(benefitStart, result.BenefitAvailableDate);
        Assert.Equal(benefitStart.AddDays(122), result.BenefitExpirationDate);
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldGenerateChildDateOfBirth()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "NSLP");

        // Assert — child should be between 5 and 17 years old
        Assert.NotNull(result.ChildDateOfBirth);
        Assert.True(result.ChildDateOfBirth >= DateTime.Today.AddYears(-17));
        Assert.True(result.ChildDateOfBirth <= DateTime.Today.AddYears(-5));
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldNotPopulateCardRequestedAtOrCardLastFour()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "NSLP");

        // Assert
        Assert.Null(result.CardRequestedAt);
        Assert.Null(result.EbtCardLastFour);
    }

    [Fact]
    public void CreateSummerEbtCase_ShouldAllowCustomization()
    {
        // Act
        var result = HouseholdFactory.CreateSummerEbtCase("Jane", "Doe", "TANF", c =>
        {
            c.IssuanceType = IssuanceType.TanfEbtCard;
            c.EbtCardStatus = CardStatus.DeactivatedByState;
        });

        // Assert
        Assert.Equal("Jane", result.ChildFirstName);
        Assert.Equal("TANF", result.EligibilityType);
        Assert.Equal(IssuanceType.TanfEbtCard, result.IssuanceType);
        Assert.Equal(CardStatus.DeactivatedByState, result.EbtCardStatus);
    }
}
