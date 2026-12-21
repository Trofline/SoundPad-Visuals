using SoundPad_Visuals.Core;
using Xunit;

public class SoundlistParserTests
{
    private const string Spl = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Soundlist url="C:\x\Edited.spl" saved="0">
          <Sound hash="h1" url="C:\s\ba dum tss.mp3" artist="" title="ba dum tss" duration="0:02" keyModifiers="0" key="99" addedOn="2025-01-25"/>
          <Sound hash="h2" url="C:\s\huh.mp3" artist="Someone" title="Huh" duration="0:01" keyModifiers="6" key="112" addedOn="2025-03-17"/>
          <Sound hash="h3" url="C:\s\nokey.m4a" artist="" title="" duration="0:05" addedOn="2025-03-17"/>
          <Categories>
            <Category type="1" icon="stock_icon_meowpad" hidden="true"/>
            <Category name="Memes" icon="x"><Sound id="2"/></Category>
          </Categories>
          <Hotbar><HotbarPage/></Hotbar>
        </Soundlist>
        """;

    [Fact]
    public void ParsesSoundsHotkeysAndCategories()
    {
        var list = SoundlistParser.Parse(Spl);
        Assert.Equal(3, list.Count);

        Assert.Equal(1, list[0].Index);
        Assert.Equal("ba dum tss", list[0].Title);
        Assert.Equal("Num 3", list[0].DisplayHotkey);

        Assert.Equal("Strg + Umschalt + F1", list[1].SoundpadHotkey);
        Assert.Equal("Memes", list[1].Category);

        Assert.False(list[2].HasHotkey);
        Assert.False(string.IsNullOrEmpty(list[2].Title)); // Titel fällt auf den Dateinamen zurück
    }

    [Fact]
    public void ParsesRemoteGetSoundlistWithIndexAttribute()
    {
        const string xml = """<Soundlist><Sound index="5" url="a.mp3" title="A" duration="0:01" playCount="7"/><Sound index="9" url="b.mp3" title="B"/></Soundlist>""";
        var list = SoundlistParser.Parse(xml);
        Assert.Equal(new[] { 5, 9 }, list.Select(s => s.Index));
        Assert.Equal(7, list[0].PlayCount);
    }

    [Fact]
    public void EmptySoundlistGivesEmptyList()
    {
        Assert.Empty(SoundlistParser.Parse("<Soundlist><Categories/></Soundlist>"));
    }

    [Fact]
    public void ParsesStats()
    {
        var stats = SoundlistParser.ParseStats("""<Stats><Sound hash="h1" playCount="15"/><Sound hash="h2" playCount="x"/></Stats>""");
        Assert.Equal(15, stats["h1"]);
        Assert.Equal(0, stats["h2"]);
    }

    [Fact]
    public void CustomLabelOverridesSoundpadHotkey()
    {
        var s = new SoundEntry { Title = "x", HotkeyKey = 0x70 };
        Assert.Equal("F1", s.DisplayHotkey);
        s.CustomLabel = "Maus 4";
        Assert.Equal("Maus 4", s.DisplayHotkey);
        Assert.True(s.IsCustom);
        s.CustomLabel = "";
        Assert.Equal("F1", s.DisplayHotkey);
    }

    [Fact]
    public void FolderScanFindsAudioFiles()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "b.mp3"), "");
            File.WriteAllText(Path.Combine(dir.FullName, "a.WAV"), "");
            File.WriteAllText(Path.Combine(dir.FullName, "notes.txt"), "");
            Directory.CreateDirectory(Path.Combine(dir.FullName, "Memes"));
            File.WriteAllText(Path.Combine(dir.FullName, "Memes", "c.ogg"), "");

            var flat = SoundlistParser.FromFolder(dir.FullName, false);
            Assert.Equal(new[] { "a", "b" }, flat.Select(s => s.Title));

            var deep = SoundlistParser.FromFolder(dir.FullName, true);
            Assert.Equal(3, deep.Count);
            Assert.Equal("Memes", deep.Single(s => s.Title == "c").Category);
        }
        finally { dir.Delete(true); }
    }
}

public class KeyNamesTests
{
    [Theory]
    [InlineData(0, 0x60, "Num 0")]
    [InlineData(0, 0x69, "Num 9")]
    [InlineData(0, 0x78, "F9")]
    [InlineData(2, 0x31, "Strg + 1")]
    [InlineData(3, 0x41, "Strg + Alt + A")]
    [InlineData(0, 0x05, "Maus 4")]
    [InlineData(0, 0, "")]
    public void FormatsKeys(int mods, int vk, string expected) => Assert.Equal(expected, KeyNames.Format(mods, vk));
}

public class SettingsTests
{
    [Fact]
    public void RoundTripsAndSurvivesBrokenFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"so-{Guid.NewGuid()}.json");
        try
        {
            var s = new AppSettings { Opacity = 0.5, Sort = SortMode.MostPlayed };
            s.CustomLabels["c:\\a.mp3"] = "Maus 5";
            s.Favorites.Add("c:\\b.mp3");
            s.Save(path);

            var loaded = AppSettings.Load(path);
            Assert.Equal(0.5, loaded.Opacity);
            Assert.Equal(SortMode.MostPlayed, loaded.Sort);
            Assert.Equal("Maus 5", loaded.CustomLabels["C:\\A.MP3"]); // Groß/Klein egal
            Assert.Contains("C:\\B.mp3", loaded.Favorites);
            Assert.True(double.IsNaN(loaded.Left));

            File.WriteAllText(path, "{ kaputt");
            var fallback = AppSettings.Load(path);
            Assert.Equal(0.85, fallback.Opacity);
            Assert.True(File.Exists(path + ".broken"));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".broken");
        }
    }
}

public class LegacyImportTests
{
    [Fact]
    public void ImportsOnlyRealLabels()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var sounds = Path.Combine(dir.FullName, "sounds.txt");
            var hotkeys = Path.Combine(dir.FullName, "hotkeys.txt");
            File.WriteAllLines(sounds, Enumerable.Range(1, 12).Select(i => $"Sound{i}"));
            File.WriteAllText(hotkeys, "[Page1]\nSound 1=Strg+1\nSound 2=2\nSound 3=a=b\n[Page2]\nSound 1=Num 5\nSound 2=12\n");

            var map = LegacyImport.Read(sounds, hotkeys);
            Assert.Equal("Strg+1", map["Sound1"]);
            Assert.False(map.ContainsKey("Sound2"));   // automatisch erzeugte Zahl
            Assert.Equal("a=b", map["Sound3"]);         // '=' in der Beschriftung
            Assert.Equal("Num 5", map["Sound11"]);      // Seite 2, Platz 1
            Assert.False(map.ContainsKey("Sound12"));
        }
        finally { dir.Delete(true); }
    }
}

public class CloneTests
{
    [Fact]
    public void CloneIsIndependentAndKeepsNaN()
    {
        var s = new AppSettings();
        s.CustomLabels["a"] = "x";
        var c = s.Clone();
        c.CustomLabels["b"] = "y";
        c.ToggleOverlay.Key = 0x70;
        Assert.False(s.CustomLabels.ContainsKey("b"));
        Assert.Equal(0x60, s.ToggleOverlay.Key);
        Assert.True(double.IsNaN(c.Left));
        Assert.Equal("x", c.CustomLabels["A"]);
    }
}

public class MigrationTests
{
    [Fact]
    public void OldSettingsGetMinimalDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"so-{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, """{ "ShowIndex": true, "ShowDuration": true, "Width": 380, "Height": 520, "CustomLabels": { "a": "b" } }""");
            var s = AppSettings.Load(path);
            Assert.False(s.ShowIndex);
            Assert.False(s.ShowDuration);
            Assert.Equal(300, s.Width);
            Assert.Equal("b", s.CustomLabels["a"]); // Nutzerdaten bleiben
            Assert.Equal(AppSettings.CurrentVersion, s.SettingsVersion);
        }
        finally { File.Delete(path); }
    }
}

public class SoundpadHotkeyMapTests
{
    [Fact]
    public void DecodesRealRegistryValue()
    {
        // Echter Wert: Sound 7 = Strg+Umschalt+F1, Sound 8 = Alt+Num5
        var map = SoundpadHotkeyMap.Parse("6:393328|7:65637");
        var sounds = Enumerable.Range(1, 10).Select(i => new SoundEntry { Index = i, Title = $"s{i}" }).ToList();
        Assert.Equal(2, SoundpadHotkeyMap.Apply(sounds, map));
        Assert.Equal("Strg + Umschalt + F1", sounds[6].DisplayHotkey);
        Assert.Equal("Alt + Num 5", sounds[7].DisplayHotkey);
        Assert.False(sounds[0].HasHotkey);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("kaputt|1:|:5|x:y")]
    public void IgnoresGarbage(string? value) => Assert.Empty(SoundpadHotkeyMap.Parse(value));
}

public class OverlayHotkeyTests
{
    [Fact]
    public void PrecedenceIsLabelThenOverlayThenSoundpad()
    {
        var s = new SoundEntry { Title = "x", HotkeyKey = 0x70 };
        Assert.Equal("F1", s.DisplayHotkey);
        s.SetOverlayHotkey(KeyNames.ModAlt, 0x31);
        Assert.Equal("Alt + 1", s.DisplayHotkey);
        Assert.True(s.IsCustom);
        s.CustomLabel = "Maus 4";
        Assert.Equal("Maus 4", s.DisplayHotkey);
        s.CustomLabel = "";
        s.SetOverlayHotkey(0, 0);
        Assert.Equal("F1", s.DisplayHotkey);
        Assert.False(s.IsCustom);
    }

    [Fact]
    public void SoundHotkeysSurviveSaveAndLoad()
    {
        var path = Path.Combine(Path.GetTempPath(), $"so-{Guid.NewGuid()}.json");
        try
        {
            var s = new AppSettings();
            s.SoundHotkeys["c:\\a.mp3"] = new HotkeySetting(KeyNames.ModControl, 0x31);
            s.Save(path);
            var l = AppSettings.Load(path);
            Assert.Equal("Strg + 1", l.SoundHotkeys["C:\\A.MP3"].ToString());
        }
        finally { File.Delete(path); }
    }
}

public class NumpadDefaultsTests
{
    [Fact]
    public void OldDefaultToggleIsMigratedToCtrlNum0()
    {
        var path = Path.Combine(Path.GetTempPath(), $"so-{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, """{ "SettingsVersion": 2, "ToggleOverlay": { "Modifiers": 3, "Key": 83 }, "LegacyNumpadControl": false }""");
            var s = AppSettings.Load(path);
            Assert.Equal("Strg + Num 0", s.ToggleOverlay.ToString());
            Assert.True(s.LegacyNumpadControl);

            // Eigene Wahl bleibt erhalten
            File.WriteAllText(path, """{ "SettingsVersion": 2, "ToggleOverlay": { "Modifiers": 0, "Key": 120 } }""");
            Assert.Equal("F9", AppSettings.Load(path).ToggleOverlay.ToString());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void FreshDefaults() => Assert.Equal("Strg + Num 0", new AppSettings().ToggleOverlay.ToString());
}

public class SoundpadHotkeyTextTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Shift+O", "Strg + Alt + Umschalt + O")]
    [InlineData("Ctrl+Shift+F1", "Strg + Umschalt + F1")]
    [InlineData("Alt+Num5", "Alt + Num 5")]
    [InlineData("Num+", "Num +")]
    [InlineData("Ctrl++", "Strg + +")]
    [InlineData("F9", "F9")]
    public void TranslatesToGerman(string input, string expected) => Assert.Equal(expected, SoundpadHotkeyText.ToGerman(input));

    [Theory]
    [InlineData("Ctrl+Shift+F1", true)]
    [InlineData("Alt+Num5", true)]
    [InlineData("F12", true)]
    [InlineData("Amenakeu.m4a", false)]
    [InlineData("0:03", false)]
    [InlineData("4", false)]
    [InlineData("", false)]
    [InlineData("99% von Euch sind … RATTEN   Inscope21 aka Karl Ess.m4a", false)]
    public void RecognisesHotkeys(string text, bool expected) => Assert.Equal(expected, SoundpadHotkeyText.IsHotkey(text));

    [Fact]
    public void LiveTextWinsOverStoredKey()
    {
        var s = new SoundEntry { HotkeyKey = 0x70, LiveHotkeyText = "Strg + Alt + Umschalt + O" };
        Assert.Equal("Strg + Alt + Umschalt + O", s.DisplayHotkey);
    }
}
