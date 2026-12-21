using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;
using SunCode.Sdk;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.ViewModels;

public sealed partial class DesktopViewModel : ObservableObject, IDisposable
{
    public bool IsAgentHealthy => DiagnosticsText.Contains("Ready", StringComparison.Ordinal);

    public async Task<bool> SaveCredentialAsync(string provider, string apiKey)
    {
        if (!EnsureSdk() || string.IsNullOrWhiteSpace(provider)) return false;
        if (string.IsNullOrWhiteSpace(apiKey)) return false;
        IsBusy = true;
        try
        {
            await _sdk!.SetCredentialAsync(new SetCredentialRequest(provider, apiKey.Trim()));
            await LoadCredentialsAsync();
            await LoadModelsAsync();
            StatusText = "Credential stored";
            return true;
        }
        catch (Exception exception)
        {
            RecordCredentialFailure(provider, exception);
            ReportError(exception);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> CheckCredentialAsync(string provider)
    {
        if (!EnsureSdk() || string.IsNullOrWhiteSpace(provider)) return false;
        try
        {
            await _sdk!.CheckCredentialAsync(provider);
            await LoadCredentialsAsync();
            await LoadModelsAsync();
            return true;
        }
        catch (Exception exception)
        {
            RecordCredentialFailure(provider, exception);
            ReportError(exception);
            return false;
        }
    }

    public async Task<bool> RemoveCredentialAsync(string provider)
    {
        if (!EnsureSdk() || string.IsNullOrWhiteSpace(provider)) return false;
        IsBusy = true;
        try
        {
            await _sdk!.RemoveCredentialAsync(provider);
            await LoadCredentialsAsync();
            await LoadModelsAsync();
            StatusText = "Credential removed";
            return true;
        }
        catch (Exception exception)
        {
            RecordCredentialFailure(provider, exception);
            ReportError(exception);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RecordCredentialFailure(string provider, Exception exception)
    {
        if (exception is not SdkException sdkError) return;
        var status = sdkError.Code switch
        {
            "credential_missing" => "missing",
            "credential_locked" => "locked",
            "credential_access_denied" => "access_denied",
            "credential_store_unavailable" or "credential_unavailable" => "unavailable",
            _ => null,
        };
        if (status is null) return;
        var current = Credentials.FirstOrDefault(item => item.Provider == provider);
        if (current is null) return;
        Credentials[Credentials.IndexOf(current)] = current with { Configured = false, Status = status };
        RefreshProviderConfigurationStates();
    }

    public async Task<bool> SaveProviderEndpointAsync(string provider, string? endpoint)
    {
        if (!EnsureSdk()) return false;
        provider = provider.Trim();
        endpoint = endpoint?.Trim() ?? string.Empty;
        if (provider.Length == 0 || endpoint.Length == 0)
        {
            StatusText = "Provider URL is required";
            return false;
        }
        IsBusy = true;
        try
        {
            await _sdk!.SetProviderEndpointAsync(new ProviderEndpointRequest(provider, endpoint));
            await LoadModelsAsync();
            StatusText = "Provider URL saved";
            ConnectionState = "connected";
            return true;
        }
        catch (Exception exception)
        {
            ReportError(exception);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    internal string? DefaultModelId { get; private set; }

    public async Task SaveDefaultModelAsync(ModelItem model)
    {
        if (!EnsureSdk()) return;
        await RunAsync(async () =>
        {
            await _sdk!.SetSettingAsync(new SetSettingRequest(
                "global", null, null, "default_model", JsonSerializer.SerializeToElement(model.Id)));
            DefaultModelId = model.Id;
            if (SelectedSession is null) SelectedModel = model;
        }, "Default model saved");
    }

    public Task SaveThemeAsync(string mode) => AppSettings.SaveThemeAsync(this, mode);

    public Task SaveLanguageAsync(string locale) => AppSettings.SaveLanguageAsync(this, locale);

    public Task<bool> SaveLoggingSettingsAsync(string level, string? directory, string maxBytesText, string retentionText) =>
        AppSettings.SaveLoggingSettingsAsync(this, level, directory, maxBytesText, retentionText);

    public Task<bool> SaveImageDirectoryAsync(string? directory) => AppSettings.SaveImageDirectoryAsync(this, directory);

    public async Task LoadProjectToolCallLimitAsync()
    {
        ToolCallLimit = DefaultToolCallLimit;
        if (_sdk is null || SelectedProject is null) return;

        try
        {
            var result = await _sdk.GetSettingsAsync(new(SelectedProject.ProjectId, null));
            var setting = result.Settings.FirstOrDefault(item => item.Key == "tool_call_limit");
            if (setting is not null
                && setting.Value.TryGetInt32(out var limit)
                && limit is >= 1 and <= MaxToolCallLimit)
            {
                ToolCallLimit = limit;
            }
        }
        catch (Exception exception)
        {
            ReportError(exception);
        }
    }

    public async Task<bool> SaveProjectToolCallLimitAsync(int limit)
    {
        if (!EnsureSdk() || SelectedProject is null)
        {
            StatusText = "Open a project to configure its tool-call limit";
            return false;
        }
        if (limit is < 1 or > MaxToolCallLimit)
        {
            StatusText = LocalizationService.GetString("LocInvalidToolLimit", "Enter a whole number from 1 to 256.");
            return false;
        }

        IsBusy = true;
        try
        {
            await _sdk!.SetSettingAsync(new SetSettingRequest(
                "project",
                SelectedProject.ProjectId,
                null,
                "tool_call_limit",
                JsonSerializer.SerializeToElement(limit)));
            ToolCallLimit = limit;
            StatusText = LocalizationService.GetString("LocToolLimitSaved", "Project tool-call limit saved.");
            ConnectionState = "connected";
            return true;
        }
        catch (Exception exception)
        {
            ReportError(exception);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public bool IsProviderConfigured(string provider) =>
        Credentials.Any(item => item.Provider == provider && item.Configured);

    public string? ProviderCredentialMask(string provider) =>
        Credentials.FirstOrDefault(item => item.Provider == provider)?.MaskedValue;

    public string ProviderCredentialStatus(string provider) =>
        Credentials.FirstOrDefault(item => item.Provider == provider)?.Status ?? "missing";

    public string ProviderModels(string provider)
    {
        var models = Models.Where(item => item.Provider == provider).Select(item => item.Display).ToArray();
        return models.Length == 0 ? "No models available" : string.Join(Environment.NewLine, models);
    }

    public string ProviderEndpoint(string provider) =>
        Providers.FirstOrDefault(item => item.Id == provider)?.ApiBase ?? string.Empty;
}
