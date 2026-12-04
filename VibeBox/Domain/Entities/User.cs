namespace Domain.Entities;

public sealed class User
{
    public const int DisplayNameMaxLength = 64;

    public Guid Id { get; private set; }

    public string Email { get; private set; } = null!;

    public string DisplayName { get; private set; } = null!;

    /// <summary>
    /// Identifies the current avatar object; a new id is issued on every upload,
    /// so avatar URLs can be cached indefinitely.
    /// </summary>
    public Guid? AvatarId { get; private set; }

    public string? AvatarContentType { get; private set; }

    public string PasswordHash { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public ICollection<RefreshToken> RefreshTokens { get; private set; }
        = new List<RefreshToken>();

    private User()
    {
    }

    public User(
        Guid id,
        string email,
        string passwordHash,
        DateTime createdAtUtc)
    {
        Id = id;
        Email = email;
        PasswordHash = passwordHash;
        CreatedAtUtc = createdAtUtc;
        DisplayName = GetDefaultDisplayName(email);
    }

    public static string GetAvatarStorageKey(Guid avatarId) => $"avatars/{avatarId}";

    public void UpdateDisplayName(string displayName)
    {
        var normalized = displayName.Trim();

        if (normalized.Length is 0 or > DisplayNameMaxLength)
        {
            throw new ArgumentException(
                $"Display name must be between 1 and {DisplayNameMaxLength} characters.",
                nameof(displayName));
        }

        DisplayName = normalized;
    }

    public void SetAvatar(Guid avatarId, string contentType)
    {
        AvatarId = avatarId;
        AvatarContentType = contentType;
    }

    public void RemoveAvatar()
    {
        AvatarId = null;
        AvatarContentType = null;
    }

    public void ChangePasswordHash(string passwordHash)
    {
        PasswordHash = passwordHash;
    }

    private static string GetDefaultDisplayName(string email)
    {
        var localPart = email.Split('@')[0];

        return localPart.Length > DisplayNameMaxLength
            ? localPart[..DisplayNameMaxLength]
            : localPart;
    }
}
