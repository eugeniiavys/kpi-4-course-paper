using CityScript.Api.Domain;

namespace CityScript.Api.Features.Auth.Shared;

public sealed record UserDto(Guid Id, string Email, string DisplayName, UserRole Role)
{
    /// <summary>DTO користувача без чутливих полів.</summary>
    public static UserDto From(User u) => new(u.Id, u.Email, u.DisplayName, u.Role);
}

/// <summary>Відповідь реєстрації й входу: access token (JWT, 12 год) і дані користувача.</summary>
public sealed record AuthResponse(string AccessToken, UserDto User);
