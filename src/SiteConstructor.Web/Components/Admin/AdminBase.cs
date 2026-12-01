using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace SiteConstructor.Web.Components.Admin;

/// <summary>Общее для интерактивных страниц админки: текущий редактор и сообщения об успехе/ошибке.</summary>
public abstract class AdminBase : ComponentBase
{
    [CascadingParameter] public Task<AuthenticationState>? AuthState { get; set; }

    protected string? Message { get; set; }
    protected string? Error { get; set; }
    protected string? UserName { get; private set; }
    protected int UserId { get; private set; }

    protected override async Task OnInitializedAsync()
    {
        if (AuthState is not null)
        {
            var user = (await AuthState).User;
            UserName = user.Identity?.Name;
            UserId = int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;
        }
        await LoadAsync();
    }

    protected virtual Task LoadAsync() => Task.CompletedTask;

    /// <summary>Выполнить действие: ArgumentException/InvalidOperationException показываются пользователю текстом.</summary>
    protected async Task Run(Func<Task> action, string? success = null)
    {
        Message = null;
        Error = null;
        try
        {
            await action();
            Message = success;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException or KeyNotFoundException or System.Text.Json.JsonException)
        {
            Error = ex.Message;
        }
    }
}
