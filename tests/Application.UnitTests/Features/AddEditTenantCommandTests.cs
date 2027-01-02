#nullable enable
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Features.Tenants.Commands.AddEdit;
using CleanArchitecture.Blazor.Application.Features.Tenants.DTOs;
using CleanArchitecture.Blazor.Application.UnitTests.TrdBx;
using CleanArchitecture.Blazor.Domain.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.Features;

/// <summary>Only IsNew may create: editing a tenant that was deleted must not bring it back.</summary>
public class AddEditTenantCommandTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp() => _db = await TrdBxTestDb.CreateAsync();

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private async Task<bool> SendAsync(AddEditTenantCommand command) =>
        (await new AddEditTenantCommandHandler(_db.Factory.Object, new MapsterObjectMapper(MapsterConfiguration.Create()),
            Mock.Of<IDataSourceService<TenantDto>>()).Handle(command, CancellationToken.None)).Succeeded;

    private async Task<string?[]> NamesAsync()
    {
        await using var context = _db.CreateContext();
        return await context.Tenants.Select(t => t.Name).ToArrayAsync();
    }

    [Test]
    public async Task Creates_a_new_tenant()
    {
        (await SendAsync(new AddEditTenantCommand { IsNew = true, Name = "New" })).Should().BeTrue();
        (await NamesAsync()).Should().Equal("New");
    }

    [Test]
    public async Task Edits_an_existing_tenant()
    {
        await _db.SeedAsync(new Tenant { Id = "t1", Name = "Old" });

        (await SendAsync(new AddEditTenantCommand { Id = "t1", Name = "Renamed" })).Should().BeTrue();
        (await NamesAsync()).Should().Equal("Renamed");
    }

    [Test]
    public async Task An_edit_never_creates_a_tenant()
    {
        (await SendAsync(new AddEditTenantCommand { Id = "gone", Name = "X" })).Should().BeFalse();
        (await NamesAsync()).Should().BeEmpty();
    }
}
