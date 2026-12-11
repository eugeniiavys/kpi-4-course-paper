using System.Security.Claims;
using CityScript.Api.Common.Auth;
using CityScript.Api.Domain;

namespace CityScript.Api.Features.Scenarios.Shared;

/// <summary>
/// Хто що може робити зі сценарієм за його id. Тимчасовий гостьовий сценарій (без власника) доступний
/// за id будь-кому — UUID не вгадати; збережений — лише власнику (адмін може переглядати).
/// Чужий збережений сценарій видно тільки через публічне посилання <c>/p/{slug}</c>.
/// </summary>
public static class ScenarioAccess
{
    /// <summary>Чи можна переглядати сценарій за id.</summary>
    public static bool CanView(Scenario s, ClaimsPrincipal user) =>
        !s.IsHiddenByAdmin && (s.OwnerId is null || s.OwnerId == user.UserId() || user.IsAdmin());

    /// <summary>Чи можна замінювати точки: гостьовий — будь-хто з id, збережений — лише власник.</summary>
    public static bool CanChangePoints(Scenario s, ClaimsPrincipal user) =>
        !s.IsHiddenByAdmin && (s.OwnerId is null || s.OwnerId == user.UserId());

    /// <summary>Чи є користувач власником збереженого сценарію (редагування, видалення, публікація).</summary>
    public static bool IsOwner(Scenario s, ClaimsPrincipal user) =>
        s.OwnerId is not null && s.OwnerId == user.UserId();
}
