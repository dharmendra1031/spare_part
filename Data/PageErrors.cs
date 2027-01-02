using Microsoft.AspNetCore.Mvc;

namespace Garage_spare_parts.Data;

internal static class PageErrors
{
    // Full browser navigation only. AJAX, JSON and other clients retain their HTTP response.
    public static bool IsNavigation(HttpRequest request) =>
        (request.Headers["Sec-Fetch-Mode"].Count == 0 || request.Headers["Sec-Fetch-Mode"] == "navigate") &&
        request.Headers["X-Requested-With"] != "XMLHttpRequest" &&
        request.Headers.Accept.Any(value => value?.Contains("text/html", StringComparison.OrdinalIgnoreCase) == true);

    public static IActionResult Result(Controller controller, int status, string? message = null)
    {
        if (!IsNavigation(controller.Request))
            return message is null ? controller.Problem(statusCode: status) : controller.StatusCode(status, message);

        controller.Response.Headers.CacheControl = "no-store";
        controller.ViewData["ErrorMessage"] = message;
        var result = controller.View("~/Views/Home/Error.cshtml", status);
        result.StatusCode = status;
        return result;
    }
}
