using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using CityScript.Api.Domain;
using Microsoft.IdentityModel.Tokens;

namespace CityScript.Api.Common.Auth;

/// <summary>Видача JWT і нових значень <c>security_stamp</c>.</summary>
public sealed class JwtTokens(SymmetricSecurityKey key)
{
    public const string Issuer = "cityscript";

    public const string SubjectClaim = "sub";

    public const string RoleClaim = "role";

    public const string StampClaim = "stamp";

    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    /// <summary>Підписаний токен для користувача.</summary>
    public string Issue(User user)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            Expires = DateTime.UtcNow.Add(Lifetime),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim(SubjectClaim, user.Id.ToString()),
                new Claim(RoleClaim, user.Role.ToString()),
                new Claim(StampClaim, user.SecurityStamp),
            ]),
        };
        return new JwtSecurityTokenHandler().CreateEncodedJwt(descriptor);
    }

    /// <summary>Нове випадкове значення <c>security_stamp</c>.</summary>
    public static string NewStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}
