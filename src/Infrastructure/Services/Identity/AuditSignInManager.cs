// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace CleanArchitecture.Blazor.Infrastructure.Services;

/// <summary>Records every sign-in and failed attempt for the login history.</summary>
public class AuditSignInManager<TUser> : SignInManager<TUser>
    where TUser : class
{
    private const string LocalProvider = "Local";
    private readonly ILoginAuditRecorder _recorder;
    private string _provider = LocalProvider;

    public AuditSignInManager(
        UserManager<TUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<TUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<TUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<TUser> confirmation,
        ILoginAuditRecorder recorder)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
        _recorder = recorder;
    }

    /// <summary>
    ///     Every successful sign-in ends here (password, two-factor, recovery code, external, passkey), so this is the
    ///     only place that records a success. RefreshSignInAsync ends here too; the app does not use it.
    /// </summary>
    public override async Task SignInWithClaimsAsync(TUser user, AuthenticationProperties? authenticationProperties,
        IEnumerable<Claim> additionalClaims)
    {
        var claims = additionalClaims.ToList();
        await base.SignInWithClaimsAsync(user, authenticationProperties, claims);
        var externalProvider = claims.FirstOrDefault(c => c.Type == ClaimTypes.AuthenticationMethod)?.Value;
        await RecordAsync(user, true, externalProvider ?? _provider);
    }

    public override async Task<SignInResult> PasswordSignInAsync(TUser user, string password, bool isPersistent, bool lockoutOnFailure)
    {
        var result = await base.PasswordSignInAsync(user, password, isPersistent, lockoutOnFailure);
        await RecordFailureAsync(result, user, LocalProvider);
        return result;
    }

    public override async Task<SignInResult> ExternalLoginSignInAsync(string loginProvider, string providerKey, bool isPersistent, bool bypassTwoFactor)
    {
        var result = await base.ExternalLoginSignInAsync(loginProvider, providerKey, isPersistent, bypassTwoFactor);
        // No user means the external account is not linked yet; that continues with registration.
        await RecordFailureAsync(result, await UserManager.FindByLoginAsync(loginProvider, providerKey), loginProvider);
        return result;
    }

    public override async Task<SignInResult> TwoFactorSignInAsync(string provider, string code, bool isPersistent, bool rememberClient)
    {
        var user = await GetTwoFactorAuthenticationUserAsync();
        var result = await base.TwoFactorSignInAsync(provider, code, isPersistent, rememberClient);
        await RecordFailureAsync(result, user, LocalProvider);
        return result;
    }

    public override async Task<SignInResult> TwoFactorAuthenticatorSignInAsync(string code, bool isPersistent, bool rememberClient)
    {
        var user = await GetTwoFactorAuthenticationUserAsync();
        var result = await base.TwoFactorAuthenticatorSignInAsync(code, isPersistent, rememberClient);
        await RecordFailureAsync(result, user, LocalProvider);
        return result;
    }

    public override async Task<SignInResult> TwoFactorRecoveryCodeSignInAsync(string recoveryCode)
    {
        var user = await GetTwoFactorAuthenticationUserAsync();
        var result = await base.TwoFactorRecoveryCodeSignInAsync(recoveryCode);
        await RecordFailureAsync(result, user, LocalProvider);
        return result;
    }

    public override async Task<SignInResult> PasskeySignInAsync(string credentialJson)
    {
        _provider = "Passkey";
        try
        {
            return await base.PasskeySignInAsync(credentialJson);
        }
        finally
        {
            _provider = LocalProvider;
        }
    }

    /// <summary>A correct password that still needs the second factor is neither a success nor a failure yet.</summary>
    private Task RecordFailureAsync(SignInResult result, TUser? user, string provider) =>
        result.Succeeded || result.RequiresTwoFactor || user is null
            ? Task.CompletedTask
            : RecordAsync(user, false, provider);

    private async Task RecordAsync(TUser user, bool success, string provider) =>
        await _recorder.RecordAsync(await UserManager.GetUserIdAsync(user), await UserManager.GetUserNameAsync(user), success, provider);
}
