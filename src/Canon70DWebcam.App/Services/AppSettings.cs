using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.App.Services;

internal sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string? EdsdkDirectory { get; set; }

    public int OutputWidth { get; set; } = 1920;

    public int OutputHeight { get; set; } = 1080;

    public ScalingMode OutputScaling { get; set; } = ScalingMode.Fit;

    /// <summary>
    /// Set when the user explicitly removes the per-user virtual-camera registration. Startup
    /// auto-registration then leaves it alone until the user installs/reinstalls it manually.
    /// </summary>
    public bool VirtualCameraAutoRegistrationDisabled { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                string json = File.ReadAllText(AppPaths.SettingsFile);
                AppSettings? settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings is not null)
                {
                    if (settings.OutputWidth <= 0 || settings.OutputHeight <= 0)
                    {
                        settings.OutputWidth = 1920;
                        settings.OutputHeight = 1080;
                    }

                    return settings;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Load settings", ex);
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            string json = JsonSerializer.Serialize(this, JsonOptions);
            string temporary = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, AppPaths.SettingsFile, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Save settings", ex);
        }
    }
}
