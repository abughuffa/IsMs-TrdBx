using CleanArchitecture.Blazor.Domain.Entities;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.TrackedAssets;

public class TrackedAssetCodeOrNoTests
{
    [TestCase("5-12345", "5-12345")]
    [TestCase(null, "A0001")]
    [TestCase("", "A0001")]
    [TestCase("  ", "A0001")]
    public void GetCodeOrNo_FallsBackToTheNumberWhenThereIsNoCode(string? code, string expected)
    {
        var asset = new TrackedAsset { TrackedAssetNo = "A0001", TrackedAssetCode = code };

        asset.GetCodeOrNo().Should().Be(expected);
    }
}
