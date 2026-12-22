using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Camera;

public enum CameraValueKind
{
    Aperture,
    ShutterSpeed,
    Iso,
    ExposureCompensation,
    MeteringMode,
    WhiteBalance,
    ColorTemperature,
    PictureStyle,
    AfMode,
    LiveViewAfMode
}

/// <summary>
/// Canon's EDSDK reports many settings as numeric IDs rather than human-readable values.
/// The mappings below come from the EDSDK API reference (sections 5.2.17-5.2.80).
/// </summary>
public static class CameraValueCatalog
{
    private readonly record struct Definition(uint Value, string Label);

    private static readonly Definition[] ApertureDefinitions =
    {
        new(0x00, "Auto"),
        new(0x08, "f/1.0"),
        new(0x0B, "f/1.1"),
        new(0x0C, "f/1.2"),
        new(0x0D, "f/1.2 (1/3)"),
        new(0x10, "f/1.4"),
        new(0x13, "f/1.6"),
        new(0x14, "f/1.8"),
        new(0x15, "f/1.8 (1/3)"),
        new(0x18, "f/2.0"),
        new(0x1B, "f/2.2"),
        new(0x1C, "f/2.5"),
        new(0x1D, "f/2.5 (1/3)"),
        new(0x20, "f/2.8"),
        new(0x23, "f/3.2"),
        new(0x24, "f/3.5"),
        new(0x25, "f/3.5 (1/3)"),
        new(0x28, "f/4.0"),
        new(0x2B, "f/4.5"),
        new(0x2C, "f/4.5 (1/3)"),
        new(0x2D, "f/5.0"),
        new(0x30, "f/5.6"),
        new(0x33, "f/6.3"),
        new(0x34, "f/6.7"),
        new(0x35, "f/7.1"),
        new(0x38, "f/8.0"),
        new(0x3B, "f/9.0"),
        new(0x3C, "f/9.5"),
        new(0x3D, "f/10"),
        new(0x40, "f/11"),
        new(0x43, "f/13 (1/3)"),
        new(0x44, "f/13"),
        new(0x45, "f/14"),
        new(0x48, "f/16"),
        new(0x4B, "f/18"),
        new(0x4C, "f/19"),
        new(0x4D, "f/20"),
        new(0x50, "f/22"),
        new(0x53, "f/25"),
        new(0x54, "f/27"),
        new(0x55, "f/29"),
        new(0x58, "f/32"),
        new(0x5B, "f/36"),
        new(0x5C, "f/38"),
        new(0x5D, "f/40"),
        new(0x60, "f/45"),
        new(0x63, "f/51"),
        new(0x64, "f/54"),
        new(0x65, "f/57"),
        new(0x68, "f/64"),
        new(0x6B, "f/72"),
        new(0x6C, "f/76"),
        new(0x6D, "f/80"),
        new(0x70, "f/91"),
    };

    private static readonly Definition[] ShutterSpeedDefinitions =
    {
        new(0x00, "Auto"),
        new(0x0C, "Bulb"),
        new(0x10, "30\""),
        new(0x13, "25\""),
        new(0x14, "20\""),
        new(0x15, "20\" (1/3)"),
        new(0x18, "15\""),
        new(0x1B, "13\""),
        new(0x1C, "10\""),
        new(0x1D, "10\" (1/3)"),
        new(0x20, "8\""),
        new(0x23, "6\" (1/3)"),
        new(0x24, "6\""),
        new(0x25, "5\""),
        new(0x28, "4\""),
        new(0x2B, "3.2\""),
        new(0x2C, "3\""),
        new(0x2D, "2.5\""),
        new(0x30, "2\""),
        new(0x33, "1.6\""),
        new(0x34, "1.5\""),
        new(0x35, "1.3\""),
        new(0x38, "1\""),
        new(0x3B, "0.8\""),
        new(0x3C, "0.7\""),
        new(0x3D, "0.6\""),
        new(0x40, "0.5\""),
        new(0x43, "0.4\""),
        new(0x44, "0.3\""),
        new(0x45, "0.3\" (1/3)"),
        new(0x48, "1/4"),
        new(0x4B, "1/5"),
        new(0x4C, "1/6"),
        new(0x4D, "1/6 (1/3)"),
        new(0x50, "1/8"),
        new(0x53, "1/10 (1/3)"),
        new(0x54, "1/10"),
        new(0x55, "1/13"),
        new(0x58, "1/15"),
        new(0x5B, "1/20 (1/3)"),
        new(0x5C, "1/20"),
        new(0x5D, "1/25"),
        new(0x60, "1/30"),
        new(0x63, "1/40"),
        new(0x64, "1/45"),
        new(0x65, "1/50"),
        new(0x68, "1/60"),
        new(0x6B, "1/80"),
        new(0x6C, "1/90"),
        new(0x6D, "1/100"),
        new(0x70, "1/125"),
        new(0x73, "1/160"),
        new(0x74, "1/180"),
        new(0x75, "1/200"),
        new(0x78, "1/250"),
        new(0x7B, "1/320"),
        new(0x7C, "1/350"),
        new(0x7D, "1/400"),
        new(0x80, "1/500"),
        new(0x83, "1/640"),
        new(0x84, "1/750"),
        new(0x85, "1/800"),
        new(0x88, "1/1000"),
        new(0x8B, "1/1250"),
        new(0x8C, "1/1500"),
        new(0x8D, "1/1600"),
        new(0x90, "1/2000"),
        new(0x93, "1/2500"),
        new(0x94, "1/3000"),
        new(0x95, "1/3200"),
        new(0x98, "1/4000"),
        new(0x9B, "1/5000"),
        new(0x9C, "1/6000"),
        new(0x9D, "1/6400"),
        new(0xA0, "1/8000"),
    };

    private static readonly Definition[] IsoDefinitions =
    {
        new(0x00000000, "Auto"),
        new(0x00000040, "ISO 50"),
        new(0x00000048, "ISO 100"),
        new(0x0000004B, "ISO 125"),
        new(0x0000004D, "ISO 160"),
        new(0x00000050, "ISO 200"),
        new(0x00000053, "ISO 250"),
        new(0x00000055, "ISO 320"),
        new(0x00000058, "ISO 400"),
        new(0x0000005B, "ISO 500"),
        new(0x0000005D, "ISO 640"),
        new(0x00000060, "ISO 800"),
        new(0x00000063, "ISO 1000"),
        new(0x00000065, "ISO 1250"),
        new(0x00000068, "ISO 1600"),
        new(0x0000006B, "ISO 2000"),
        new(0x0000006D, "ISO 2500"),
        new(0x00000070, "ISO 3200"),
        new(0x00000073, "ISO 4000"),
        new(0x00000075, "ISO 5000"),
        new(0x00000078, "ISO 6400"),
        new(0x0000007B, "ISO 8000"),
        new(0x0000007D, "ISO 10000"),
        new(0x00000080, "ISO 12800"),
        new(0x00000088, "ISO 25600"),
        new(0x00000090, "ISO 51200"),
        new(0x00000098, "ISO 102400"),
        new(0x000000A0, "ISO 204800"),
        new(0x000000A8, "ISO 409600"),
    };

    private static readonly Definition[] ExposureCompensationDefinitions =
    {
        new(0xD8, "-5 EV"),
        new(0xDB, "-4 2/3 EV"),
        new(0xDC, "-4 1/2 EV"),
        new(0xDD, "-4 1/3 EV"),
        new(0xE0, "-4 EV"),
        new(0xE3, "-3 2/3 EV"),
        new(0xE4, "-3 1/2 EV"),
        new(0xE5, "-3 1/3 EV"),
        new(0xE8, "-3 EV"),
        new(0xEB, "-2 2/3 EV"),
        new(0xEC, "-2 1/2 EV"),
        new(0xED, "-2 1/3 EV"),
        new(0xF0, "-2 EV"),
        new(0xF3, "-1 2/3 EV"),
        new(0xF4, "-1 1/2 EV"),
        new(0xF5, "-1 1/3 EV"),
        new(0xF8, "-1 EV"),
        new(0xFB, "-2/3 EV"),
        new(0xFC, "-1/2 EV"),
        new(0xFD, "-1/3 EV"),
        new(0x00, "0 EV"),
        new(0x03, "+1/3 EV"),
        new(0x04, "+1/2 EV"),
        new(0x05, "+2/3 EV"),
        new(0x08, "+1 EV"),
        new(0x0B, "+1 1/3 EV"),
        new(0x0C, "+1 1/2 EV"),
        new(0x0D, "+1 2/3 EV"),
        new(0x10, "+2 EV"),
        new(0x13, "+2 1/3 EV"),
        new(0x14, "+2 1/2 EV"),
        new(0x15, "+2 2/3 EV"),
        new(0x18, "+3 EV"),
        new(0x1B, "+3 1/3 EV"),
        new(0x1C, "+3 1/2 EV"),
        new(0x1D, "+3 2/3 EV"),
        new(0x20, "+4 EV"),
        new(0x23, "+4 1/3 EV"),
        new(0x24, "+4 1/2 EV"),
        new(0x25, "+4 2/3 EV"),
        new(0x28, "+5 EV"),
    };

    private static readonly Definition[] MeteringModeDefinitions =
    {
        new(1, "Spot"),
        new(3, "Evaluative"),
        new(4, "Partial"),
        new(5, "Center-weighted"),
    };

    private static readonly Definition[] WhiteBalanceDefinitions =
    {
        new(0, "Auto"),
        new(1, "Daylight"),
        new(2, "Cloudy"),
        new(3, "Tungsten"),
        new(4, "Fluorescent"),
        new(5, "Flash"),
        new(6, "Manual (white card)"),
        new(8, "Shade"),
        new(9, "Color temperature"),
        new(10, "Custom PC-1"),
        new(11, "Custom PC-2"),
        new(12, "Custom PC-3"),
        new(15, "Manual 2"),
        new(16, "Manual 3"),
        new(18, "Manual 4"),
        new(19, "Manual 5"),
        new(20, "Custom PC-4"),
        new(21, "Custom PC-5"),
    };

    private static readonly Definition[] PictureStyleDefinitions =
    {
        new(0x0081, "Standard"),
        new(0x0082, "Portrait"),
        new(0x0083, "Landscape"),
        new(0x0084, "Neutral"),
        new(0x0085, "Faithful"),
        new(0x0086, "Monochrome"),
        new(0x0087, "Auto"),
        new(0x0088, "Fine Detail"),
        new(0x0021, "User 1"),
        new(0x0022, "User 2"),
        new(0x0023, "User 3"),
        new(0x0041, "PC 1"),
        new(0x0042, "PC 2"),
        new(0x0043, "PC 3"),
    };

    private static readonly Definition[] AfModeDefinitions =
    {
        new(0, "One-Shot AF"),
        new(1, "AI Servo AF"),
        new(2, "AI Focus AF"),
        new(3, "Manual Focus"),
    };

    private static readonly Definition[] LiveViewAfModeDefinitions =
    {
        new(0, "Quick AF"),
        new(1, "Live AF (FlexiZone-Single)"),
        new(2, "Live AF + Face detection"),
        new(3, "Live AF (FlexiZone-Multi)"),
    };

    private static readonly Definition[] ColorTemperatureDefinitions =
        Enumerable.Range(25, 76).Select(i => new Definition((uint)(i * 100), $"{i * 100} K")).ToArray();

    private static readonly Dictionary<uint, string> AeModeLabels = new()
    {
        [0] = "Program AE",
        [1] = "Shutter-Priority AE",
        [2] = "Aperture-Priority AE",
        [3] = "Manual",
        [4] = "Bulb",
        [5] = "Auto Depth-of-Field",
        [6] = "Depth-of-Field AE",
        [7] = "Custom 1",
        [8] = "Lock",
        [9] = "Auto",
        [10] = "Night Scene Portrait",
        [11] = "Sports",
        [12] = "Portrait",
        [13] = "Landscape",
        [14] = "Close-up",
        [15] = "Flash Off",
        [16] = "Custom 2",
        [17] = "Custom 3",
        [19] = "Creative Auto",
        [20] = "Movie",
        [21] = "Photo in Movie",
        [22] = "Scene Intelligent Auto",
        [23] = "Night Scenes",
        [24] = "Backlit Scenes",
        [25] = "SCN",
        [26] = "Children",
        [27] = "Food",
        [28] = "Candlelight Portraits",
        [29] = "Creative Filter",
        [30] = "Rough Monochrome",
        [31] = "Soft Focus",
        [32] = "Toy Camera",
        [33] = "Fisheye",
        [34] = "Water Color",
        [35] = "Miniature",
        [36] = "HDR Standard",
        [37] = "HDR Vivid",
        [38] = "HDR Bold",
        [39] = "HDR Embossed",
        [40] = "Movie Fantasy",
        [41] = "Movie Old",
        [42] = "Movie Memory",
        [43] = "Movie Direct Mono",
        [44] = "Movie Mini",
        [46] = "Group Photo",
    };

    private static Definition[] GetDefinitions(CameraValueKind kind) => kind switch
    {
        CameraValueKind.Aperture => ApertureDefinitions,
        CameraValueKind.ShutterSpeed => ShutterSpeedDefinitions,
        CameraValueKind.Iso => IsoDefinitions,
        CameraValueKind.ExposureCompensation => ExposureCompensationDefinitions,
        CameraValueKind.MeteringMode => MeteringModeDefinitions,
        CameraValueKind.WhiteBalance => WhiteBalanceDefinitions,
        CameraValueKind.ColorTemperature => ColorTemperatureDefinitions,
        CameraValueKind.PictureStyle => PictureStyleDefinitions,
        CameraValueKind.AfMode => AfModeDefinitions,
        CameraValueKind.LiveViewAfMode => LiveViewAfModeDefinitions,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    public static string Label(CameraValueKind kind, uint value)
    {
        Definition[] definitions = GetDefinitions(kind);
        foreach (Definition definition in definitions)
        {
            if (definition.Value == value)
            {
                return definition.Label;
            }
        }

        return $"Unknown (0x{value:X})";
    }

    public static string AeModeLabel(uint? mode)
    {
        if (mode is null || mode == 0xFFFFFFFF)
        {
            return "Unavailable";
        }

        return AeModeLabels.TryGetValue(mode.Value, out string? label)
            ? label
            : $"Unknown (0x{mode.Value:X})";
    }

    /// <summary>
    /// Builds ordered options from the values the camera says it accepts. When Canon's
    /// property description is unavailable, the complete EDSDK table is used as a fallback.
    /// </summary>
    public static IReadOnlyList<CameraOption> BuildOptions(
        CameraValueKind kind,
        IReadOnlyList<uint>? availableValues,
        uint? currentValue)
    {
        Definition[] definitions = GetDefinitions(kind);

        if (availableValues is null)
        {
            var all = new List<CameraOption>(definitions.Length);
            foreach (Definition definition in definitions)
            {
                all.Add(new CameraOption(definition.Value, definition.Label));
            }

            if (currentValue is uint current && current != 0xFFFFFFFF && all.All(o => o.Value != current))
            {
                all.Insert(0, new CameraOption(current, Label(kind, current)));
            }

            return all;
        }

        var order = new Dictionary<uint, (int Rank, string Label)>();
        for (int i = 0; i < definitions.Length; i++)
        {
            order[definitions[i].Value] = (i, definitions[i].Label);
        }

        var ranked = new List<(int Rank, uint Value, string Label)>();
        foreach (uint value in availableValues.Distinct())
        {
            if (value == 0xFFFFFFFF)
            {
                continue;
            }

            if (order.TryGetValue(value, out (int Rank, string Label) known))
            {
                ranked.Add((known.Rank, value, known.Label));
            }
            else
            {
                ranked.Add((int.MaxValue, value, Label(kind, value)));
            }
        }

        ranked.Sort((a, b) =>
        {
            int rank = a.Rank.CompareTo(b.Rank);
            return rank != 0 ? rank : a.Value.CompareTo(b.Value);
        });

        var options = ranked.Select(x => new CameraOption(x.Value, x.Label)).ToList();
        if (currentValue is uint present && present != 0xFFFFFFFF && options.All(o => o.Value != present))
        {
            options.Insert(0, new CameraOption(present, Label(kind, present)));
        }

        return options;
    }

    public static IReadOnlyList<uint> AllValues(CameraValueKind kind) =>
        GetDefinitions(kind).Select(d => d.Value).ToArray();

    public static string ScalingModeLabel(ScalingMode mode) =>
        mode == ScalingMode.Fill ? "Fill frame (crop edges)" : "Fit image (letterbox)";
}
