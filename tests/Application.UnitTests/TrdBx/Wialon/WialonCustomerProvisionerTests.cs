#nullable enable
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Wialon;

/// <summary>Initial password of a new customer's Wialon user: secret prefix + user name.</summary>
public class WialonCustomerProvisionerTests
{
    private TrdBxTestDb _db = null!;
    private Mock<IWialonService> _wialon = null!;
    private WialonCustomerProvisioner _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        _wialon = new Mock<IWialonService>();
        _wialon.Setup(w => w.GetSessionUserIdAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1L);
        _wialon.Setup(w => w.CreateUserAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(100L);

        var accessRights = new Mock<IWialonAccessRightsService>();
        accessRights.SetReturnsDefault(Task.FromResult(Result.Success()));

        _sut = new WialonCustomerProvisioner(_db.Factory.Object, _wialon.Object, accessRights.Object,
            NullLogger<WialonCustomerProvisioner>.Instance);

        await _db.SeedAsync(new Customer { Id = 1, Name = "Parent", Account = "Par", UserName = "par", BillingPlan = BillingPlan.Basic });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    [Test]
    public async Task New_user_gets_prefix_plus_user_name()
    {
        _wialon.SetupGet(w => w.CustomerPasswordPrefix).Returns("Test#1");

        await _sut.ProvisionAsync(1);

        _wialon.Verify(w => w.CreateUserAsync(1, "par", "Test#1par", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Without_a_prefix_no_user_is_created()
    {
        _wialon.SetupGet(w => w.CustomerPasswordPrefix).Returns(string.Empty);

        var result = await _sut.ProvisionAsync(1);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("CustomerPasswordPrefix");
        _wialon.Verify(w => w.CreateUserAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
