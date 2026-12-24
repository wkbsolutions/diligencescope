using DiligenceScope.Core.Engagements;

namespace DiligenceScope.Core.Auditing;

/// <summary>
/// The fixed action strings stored in audit rows. Audit rows never hold free text: an entity refuses any action not
/// listed here, and each kind of outcome has its own action.
/// </summary>
public static class AuditActions
{
    // Account events (AccountSecurityEvent): things that happen to a person's account.

    /// <summary>Signed in with a password; no second step was needed.</summary>
    public const string SignInSucceeded = "account.sign_in.succeeded";

    /// <summary>The password was right and the second step was asked for.</summary>
    public const string SignInTwoFactorRequired = "account.sign_in.two_factor_required";

    /// <summary>A wrong password for an existing account.</summary>
    public const string SignInFailed = "account.sign_in.failed";

    /// <summary>The account can't sign in yet (email not confirmed).</summary>
    public const string SignInNotAllowed = "account.sign_in.not_allowed";

    /// <summary>A sign-in step was refused because the account is locked, including the attempt that locked it.</summary>
    public const string SignInLockedOut = "account.sign_in.locked_out";

    public const string TwoFactorSignInSucceeded = "account.two_factor.sign_in.succeeded";

    public const string TwoFactorSignInFailed = "account.two_factor.sign_in.failed";

    /// <summary>Signed in with a recovery code, which is now used up.</summary>
    public const string RecoveryCodeSignInSucceeded = "account.recovery_code.sign_in.succeeded";

    public const string RecoveryCodeSignInFailed = "account.recovery_code.sign_in.failed";

    public const string TwoFactorEnabled = "account.two_factor.enabled";

    public const string TwoFactorDisabled = "account.two_factor.disabled";

    /// <summary>The authenticator key was replaced; two-factor is off until the new key is verified.</summary>
    public const string TwoFactorReset = "account.two_factor.reset";

    public const string RecoveryCodesGenerated = "account.recovery_codes.generated";

    public const string PasswordChanged = "account.password.changed";

    public const string PasswordReset = "account.password.reset";

    public const string EmailConfirmed = "account.email.confirmed";

    // Organization events (AuditEvent): changes inside an organization.

    public const string EngagementDeleted = "engagement.deleted";

    public const int MaxLength = 64;

    /// <summary>Every account action.</summary>
    public static IReadOnlySet<string> Account { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        SignInSucceeded,
        SignInTwoFactorRequired,
        SignInFailed,
        SignInNotAllowed,
        SignInLockedOut,
        TwoFactorSignInSucceeded,
        TwoFactorSignInFailed,
        RecoveryCodeSignInSucceeded,
        RecoveryCodeSignInFailed,
        TwoFactorEnabled,
        TwoFactorDisabled,
        TwoFactorReset,
        RecoveryCodesGenerated,
        PasswordChanged,
        PasswordReset,
        EmailConfirmed,
    };

    /// <summary>Every organization action.</summary>
    public static IReadOnlySet<string> Organization { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        EngagementDeleted,
    };

    // The delete action for each soft-deletable entity. A soft-deletable entity missing here can't be deleted (the
    // persistence layer throws), and a unit test checks every soft-deletable entity in the model is listed.
    private static readonly Dictionary<Type, string> SoftDeleteActions = new()
    {
        [typeof(Engagement)] = EngagementDeleted,
    };

    /// <summary>The action recorded when an entity of <paramref name="entityType"/> is soft-deleted.</summary>
    public static string SoftDeleteActionFor(Type entityType) =>
        SoftDeleteActions.TryGetValue(entityType, out var action)
            ? action
            : throw new InvalidOperationException($"No audit action is defined for deleting a {entityType.Name}.");
}
