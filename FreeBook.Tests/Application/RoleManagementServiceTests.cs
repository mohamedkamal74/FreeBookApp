using System;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

/// <summary>
/// Exercises the role guards against the real Identity stores: the built-in roles are
/// referenced by authorization attributes, so renaming or deleting them must fail, and
/// a role still assigned to a user must not disappear.
/// </summary>
public class RoleManagementServiceTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public RoleManagementServiceTests(CustomWebApplicationFactory factory) =>
        _factory = factory;

    [Fact]
    public async Task SaveAsync_TrimsTheNameAndCreatesTheRole()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var name = Unique("Trimmed");

        var result = await service.SaveAsync(new NewRole { RoleName = $"  {name}  " });

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
        Assert.True(await roles.RoleExistsAsync(name));
    }

    [Fact]
    public async Task SaveAsync_WithoutAName_ReturnsRoleNameRequired()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();

        var result = await service.SaveAsync(new NewRole { RoleName = "   " });

        Assert.Equal(ErrorCodes.RoleNameRequired, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdating_ReturnsFalseAndRenamesTheRole()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var original = Unique("Original");
        var renamed = Unique("Renamed");
        await roles.CreateAsync(new IdentityRole(original));
        var role = await roles.FindByNameAsync(original);

        var result = await service.SaveAsync(new NewRole
        {
            RoleId = role!.Id,
            RoleName = renamed
        });

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
        var stored = await roles.FindByIdAsync(role.Id);
        Assert.Equal(renamed, stored!.Name);
    }

    [Fact]
    public async Task SaveAsync_WhenTheRoleIsMissing_ReturnsRoleNotFound()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();

        var result = await service.SaveAsync(new NewRole
        {
            RoleId = Guid.NewGuid().ToString(),
            RoleName = Unique("Missing")
        });

        Assert.Equal(ErrorCodes.RoleNotFound, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_RenamingASystemRole_IsRejected()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync(Helper.Admin))
            await roles.CreateAsync(new IdentityRole(Helper.Admin));
        var admin = await roles.FindByNameAsync(Helper.Admin);

        var result = await service.SaveAsync(new NewRole
        {
            RoleId = admin!.Id,
            RoleName = "RenamedAdmin"
        });

        Assert.Equal(ErrorCodes.CannotRenameSystemRole, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_ReusingAnExistingName_IsRejected()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var first = Unique("First");
        var second = Unique("Second");
        await roles.CreateAsync(new IdentityRole(first));
        await roles.CreateAsync(new IdentityRole(second));
        var secondRole = await roles.FindByNameAsync(second);

        var result = await service.SaveAsync(new NewRole
        {
            RoleId = secondRole!.Id,
            RoleName = first
        });

        Assert.Equal(ErrorCodes.RoleNameDuplicate, result.Error?.Code);
    }

    [Fact]
    public async Task DeleteAsync_SystemRole_IsRejected()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync(Helper.Admin))
            await roles.CreateAsync(new IdentityRole(Helper.Admin));
        var admin = await roles.FindByNameAsync(Helper.Admin);

        var result = await service.DeleteAsync(admin!.Id);

        Assert.Equal(ErrorCodes.CannotDeleteSystemRole, result.Error?.Code);
        Assert.True(await roles.RoleExistsAsync(Helper.Admin));
    }

    [Fact]
    public async Task DeleteAsync_RoleAssignedToAUser_IsRejected()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleName = Unique("InUse");
        await roles.CreateAsync(new IdentityRole(roleName));
        var role = await roles.FindByNameAsync(roleName);
        var email = $"{Guid.NewGuid():N}@bookify.test";
        var user = new ApplicationUser { UserName = email, Email = email, ActiveUser = true };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, roleName)).Succeeded);

        var result = await service.DeleteAsync(role!.Id);

        Assert.Equal(ErrorCodes.RoleInUse, result.Error?.Code);
        Assert.True(await roles.RoleExistsAsync(roleName));
    }

    [Fact]
    public async Task DeleteAsync_UnusedRole_RemovesIt()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var roleName = Unique("Unused");
        await roles.CreateAsync(new IdentityRole(roleName));
        var role = await roles.FindByNameAsync(roleName);

        var result = await service.DeleteAsync(role!.Id);

        Assert.True(result.IsSuccess);
        Assert.False(await roles.RoleExistsAsync(roleName));
    }

    [Fact]
    public async Task DeleteAsync_WhenTheRoleIsGone_SucceedsIdempotently()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RoleManagementService>();

        var result = await service.DeleteAsync(Guid.NewGuid().ToString());

        Assert.True(result.IsSuccess);
    }

    private static string Unique(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}";
}
