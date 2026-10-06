using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>The Ctrl+K search box in the top bar: JSON results for the signed-in user's role (see <see cref="ISearchService"/>).</summary>
[Authorize]
public class SearchController(ISearchService search) : Controller
{
    [HttpGet("/Search")]
    public async Task<IActionResult> Index(string? q, CancellationToken ct) =>
        Json(await search.SearchAsync(User, q is { Length: > 100 } ? q[..100] : q, ct: ct));
}
