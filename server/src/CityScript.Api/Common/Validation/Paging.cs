namespace CityScript.Api.Common.Validation;

/// <summary>Номер сторінки зі query-параметра для пагінованих списків.</summary>
public static class Paging
{
    /// <summary>Більше сторінок не буває; обмеження не дає <c>(page - 1) * pageSize</c> переповнити int.</summary>
    public const int MaxPage = 10_000;

    /// <summary>Сторінка в межах 1…<see cref="MaxPage"/>; відсутня — перша.</summary>
    public static int Page(int? page) => Math.Clamp(page ?? 1, 1, MaxPage);
}
