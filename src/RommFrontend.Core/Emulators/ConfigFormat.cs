namespace RommFrontend.Core.Emulators;

/// <summary>The kinds of settings file the app can write values into.</summary>
public enum ConfigFormat
{
    /// <summary>[Section] / key = value (also TOML with plain values).</summary>
    Ini,
    /// <summary>A Qt settings file: every key has a "key\default" partner that says whether the value is the default.</summary>
    QtIni,
    /// <summary>key = "value" lines with no sections (RetroArch).</summary>
    Flat,
    /// <summary>Two-level YAML (RPCS3's config.yml).</summary>
    Yaml,
    /// <summary>XML under a root element (Cemu's settings.xml): the section is the path of parent elements ("Graphic"), the key an element in it.</summary>
    Xml,
}
