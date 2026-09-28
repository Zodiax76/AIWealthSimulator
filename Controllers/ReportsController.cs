using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// Client reports (brief §12). A client opens /Reports and always sees their own (their id comes from the cookie);
/// an admin opens /Reports/Admin/{clientId} for any client, and the admin-wide reports at /Reports/Admin.
/// </summary>
[Authorize]
public class ReportsController(IReportService reports, IAdminService admin, IAdminRepository activity, TimeProvider clock) : Controller
{
    [Authorize(Roles = Roles.Client)]
    public async Task<IActionResult> Index(string report = "profile", DateTime? from = null, DateTime? to = null, string? type = null)
    {
        var model = await reports.GetClientReportAsync(User.GetClientId()!.Value, report, from, to, type, isAdminView: false);
        return model is null ? NotFound() : View("Client", model);
    }

    [Authorize(Roles = Roles.Client)]
    public async Task<IActionResult> Export(string report, DateTime? from = null, DateTime? to = null, string? type = null)
    {
        var file = await reports.ExportCsvAsync(User.GetClientId()!.Value, report, from, to, type);
        return file is null ? NotFound() : File(file.Value.Content, "text/csv", file.Value.FileName);
    }

    [Authorize(Roles = Roles.Admin), HttpGet("Reports/Admin")]
    public async Task<IActionResult> Overview() => View(await admin.GetReportsAsync());

    [Authorize(Roles = Roles.Admin), HttpGet("Reports/Admin/{clientId:int}")]
    public async Task<IActionResult> ClientReport(int clientId, string report = "profile", DateTime? from = null, DateTime? to = null, string? type = null)
    {
        var model = await reports.GetClientReportAsync(clientId, report, from, to, type, isAdminView: true);
        return model is null ? NotFound() : View("Client", model);
    }

    [Authorize(Roles = Roles.Admin), HttpGet("Reports/Admin/{clientId:int}/Export")]
    public async Task<IActionResult> AdminExport(int clientId, string report, DateTime? from = null, DateTime? to = null, string? type = null)
    {
        var file = await reports.ExportCsvAsync(clientId, report, from, to, type);
        if (file is null) return NotFound();
        await activity.AddActivityAsync(new AdminActivity
        {
            AdminUserId = User.GetUserId(), ClientId = clientId, Action = AdminActions.ExportedReport,
            Details = $"{report} report exported as CSV.", CreatedAt = clock.GetUtcNow().UtcDateTime,
        });
        return File(file.Value.Content, "text/csv", file.Value.FileName);
    }
}
