namespace CityScript.Api.Domain;

/// <summary>Зареєстрований користувач або адміністратор (spec §3).</summary>
public sealed class User : Entity
{
    public required string Email { get; set; }

    // Хеш PBKDF2 з PasswordHasher (NFR-02); сам пароль ніде не зберігається.
    public required string PasswordHash { get; set; }

    public required string DisplayName { get; set; }

    public UserRole Role { get; set; } = UserRole.User;

    // Змінюється при виході — тоді всі раніше видані JWT стають недійсними (U-01).
    public required string SecurityStamp { get; set; }
}

/// <summary>Роль користувача; модератор = адміністратор.</summary>
public enum UserRole
{
    User,

    Admin,
}
