namespace DDOLauncher;

/// <summary>One colour theme. To add another, copy a block below, change the colours and give it a new Id.</summary>
sealed record Palette
{
    /// <summary>Saved in the settings file, so don't rename these.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Light themes also get light scrollbars and a light title bar.</summary>
    public bool Light { get; init; }

    public required Color Back { get; init; }
    public required Color Surface { get; init; }      // cards
    public required Color Field { get; init; }        // inputs, buttons
    public required Color FieldHover { get; init; }
    public required Color Border { get; init; }
    public required Color RowAlt { get; init; }       // every other list row
    public required Color Select { get; init; }       // highlighted row or menu item
    public required Color LogBack { get; init; }      // Adventure log
    public required Color Text { get; init; }
    public required Color Muted { get; init; }
    public required Color Disabled { get; init; }     // text on switched-off buttons
    public required Color Accent { get; init; }       // titles, icons, ticks (Theme.Gold)
    public required Color OnAccent { get; init; }     // the tick itself
    public required Color Primary { get; init; }      // main button (Theme.Crimson), with white text
    public required Color PrimaryHot { get; init; }
    public required Color PrimaryOff { get; init; }
    /// <summary>Accent for drawing over the game or the layout preview, which stay dark in every theme.</summary>
    public required Color Glow { get; init; }

    // Meanings, not decoration: these stay green, amber and red in every theme.
    public Color Good { get; init; } = Color.FromArgb(110, 190, 120);
    public Color Warn { get; init; } = Color.FromArgb(222, 175, 70);
    public Color Bad { get; init; } = Color.FromArgb(220, 70, 60);
    public Color Error { get; init; } = Color.IndianRed;

    /// <summary>Colours that tell servers and accounts apart (see Badges.cs). The first five belong to the current servers.</summary>
    public Color[] Groups { get; init; } =
    {
        C(120, 182, 255), C(200, 162, 255), C(92, 210, 200), C(255, 170, 110), C(246, 154, 200),
        C(178, 212, 108), C(164, 172, 255), C(226, 200, 112), C(240, 160, 150), C(150, 206, 232),
    };

    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

    /// <summary>The first one is the default.</summary>
    public static readonly Palette[] All =
    {
        new()
        {
            Id = "lantern", Name = "Lantern",
            Back = C(19, 20, 24), Surface = C(29, 31, 37), Field = C(38, 41, 49), FieldHover = C(48, 52, 62), Border = C(56, 60, 71),
            RowAlt = C(33, 35, 42), Select = C(64, 54, 32), LogBack = C(24, 25, 30),
            Text = C(236, 234, 230), Muted = C(150, 156, 168), Disabled = C(95, 100, 110),
            Accent = C(222, 175, 70), OnAccent = C(30, 24, 12), Glow = C(222, 175, 70),
            Primary = C(176, 38, 34), PrimaryHot = C(204, 56, 46), PrimaryOff = C(64, 40, 42),
        },
        new()
        {
            Id = "arcane", Name = "Arcane",
            Back = C(14, 18, 28), Surface = C(22, 28, 42), Field = C(31, 39, 57), FieldHover = C(40, 50, 72), Border = C(50, 62, 88),
            RowAlt = C(26, 33, 49), Select = C(28, 54, 90), LogBack = C(18, 23, 35),
            Text = C(229, 235, 245), Muted = C(146, 159, 183), Disabled = C(92, 104, 128),
            Accent = C(108, 182, 255), OnAccent = C(10, 22, 40), Glow = C(108, 182, 255),
            Primary = C(38, 98, 196), PrimaryHot = C(54, 112, 212), PrimaryOff = C(34, 48, 76),
        },
        new()
        {
            Id = "grove", Name = "Druid grove",
            Back = C(16, 22, 19), Surface = C(24, 33, 28), Field = C(33, 45, 38), FieldHover = C(43, 57, 49), Border = C(53, 70, 60),
            RowAlt = C(28, 38, 32), Select = C(42, 66, 38), LogBack = C(20, 27, 23),
            Text = C(230, 237, 230), Muted = C(147, 164, 152), Disabled = C(94, 109, 99),
            Accent = C(164, 208, 104), OnAccent = C(20, 30, 10), Glow = C(164, 208, 104),
            Primary = C(36, 116, 66), PrimaryHot = C(42, 128, 74), PrimaryOff = C(34, 56, 44),
        },
        new()
        {
            Id = "underdark", Name = "Underdark",
            Back = C(20, 16, 28), Surface = C(30, 25, 42), Field = C(41, 34, 57), FieldHover = C(52, 44, 72), Border = C(64, 54, 88),
            RowAlt = C(35, 29, 48), Select = C(66, 44, 98), LogBack = C(25, 20, 35),
            Text = C(236, 231, 244), Muted = C(163, 153, 182), Disabled = C(107, 98, 127),
            Accent = C(197, 154, 255), OnAccent = C(28, 14, 46), Glow = C(197, 154, 255),
            Primary = C(122, 58, 186), PrimaryHot = C(138, 74, 204), PrimaryOff = C(56, 40, 78),
        },
        new()
        {
            Id = "dragonfire", Name = "Dragonfire",
            Back = C(24, 17, 15), Surface = C(36, 26, 23), Field = C(49, 36, 31), FieldHover = C(62, 46, 40), Border = C(76, 57, 49),
            RowAlt = C(41, 30, 26), Select = C(88, 44, 22), LogBack = C(30, 21, 19),
            Text = C(243, 233, 227), Muted = C(180, 160, 150), Disabled = C(122, 104, 96),
            Accent = C(255, 146, 72), OnAccent = C(44, 18, 4), Glow = C(255, 146, 72),
            Primary = C(188, 58, 18), PrimaryHot = C(202, 70, 26), PrimaryOff = C(78, 44, 32),
        },
        new()
        {
            Id = "moonlight", Name = "Moonlight",
            Back = C(18, 18, 19), Surface = C(28, 28, 30), Field = C(40, 40, 43), FieldHover = C(51, 51, 55), Border = C(64, 64, 69),
            RowAlt = C(33, 33, 35), Select = C(60, 62, 70), LogBack = C(23, 23, 24),
            Text = C(238, 238, 240), Muted = C(158, 158, 164), Disabled = C(102, 102, 108),
            Accent = C(206, 212, 224), OnAccent = C(24, 26, 32), Glow = C(206, 212, 224),
            Primary = C(82, 92, 116), PrimaryHot = C(96, 107, 132), PrimaryOff = C(48, 50, 58),
        },
        new()
        {
            Id = "parchment", Name = "Parchment", Light = true,
            Back = C(233, 224, 205), Surface = C(246, 240, 226), Field = C(255, 252, 244), FieldHover = C(238, 229, 209), Border = C(201, 187, 158),
            RowAlt = C(240, 232, 215), Select = C(231, 213, 173), LogBack = C(242, 235, 219),
            Text = C(48, 38, 26), Muted = C(104, 90, 70), Disabled = C(158, 145, 122),
            Accent = C(120, 74, 8), OnAccent = C(255, 250, 240), Glow = C(222, 175, 70),
            Primary = C(154, 34, 30), PrimaryHot = C(178, 46, 40), PrimaryOff = C(219, 198, 184),
            Good = C(34, 116, 52), Warn = C(184, 116, 0), Bad = C(190, 44, 36), Error = C(172, 34, 28),
            Groups = new[]
            {
                C(20, 86, 160), C(112, 52, 168), C(0, 98, 94), C(150, 68, 8), C(160, 36, 104),
                C(70, 98, 10), C(68, 66, 176), C(116, 84, 0), C(158, 50, 38), C(24, 92, 120),
            },
        },
    };

    public static Palette Find(string? id) => All.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}
