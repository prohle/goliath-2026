using System;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// The 100 bestiary creatures (data/bestiary.json, copied to StreamingAssets/bestiary.json). Loaded once,
/// on first use. In the editor and on desktop the file is read directly; on Android StreamingAssets
/// lives inside the APK, so it is read with UnityWebRequest, waited on synchronously (a local jar read,
/// a few milliseconds, done before the first flick). A missing or broken file leaves Records empty and
/// the game falls back to the old soldier: it never blocks on data.
/// </summary>
public static class Bestiary
{
    public const string FileName = "bestiary.json";

    [Serializable]
    public class Palette
    {
        public string body;
        public string bone;
        public string fluid;
        public string accent;
    }

    [Serializable]
    public class Movement
    {
        public string gait;
        public string tell;
    }

    [Serializable]
    public class Text
    {
        public string appearance;
        public string colour;
        public string movement;
        public string death;
    }

    [Serializable]
    public class Record
    {
        public int id;
        public string name;
        public string theme;
        public string archetype;
        public string[] features;
        public Palette palette;
        public Movement movement;
        public string death;
        public float size = 1f;
        public int hp = 1;
        public float speed = 1f;
        // Brief 28: the designed prose (the local AI's persona reads it).
        public Text text;
        // Brief 29: the lie it tells about its death, and the truth that breaks its smugness.
        public string excuse;
        public string callout;
        // Brief 34: Casper flight (hover and drift, no walk) and the archers (stop at range, fire arrows).
        public bool flies;
        public bool archer;
        // Brief 32: "broom" (the witch) or "hop" (the jack-o'-lantern); empty = walks on its body.
        public string locomotion;
        // Brief 49, story mode: the featured ghosts (two per setting; 0 = not featured) carry a history
        // (told in the setting's beat, their taunts and their persona), the truth they confess upside down,
        // and their own taunts.
        public int featured;
        public string[] backstory;
        public string confession;
        public string[] taunts;
        // Brief 61: gender for voice pack selection (male/female)
        public string gender;
        public bool Featured => featured > 0 && backstory != null && backstory.Length > 0;
        /// <summary>Brief 29: the five mini-bosses are always smug.</summary>
        public bool MiniBoss => id >= 91 && id <= 95;
    }

    [Serializable]
    public class ThemeWords
    {
        public string theme;
        public string[] words;
    }

    [Serializable]
    class BestiaryFile
    {
        public int version;
        public bool frozen;
        public int count;
        public Record[] creatures;
        public Record[] specials;
        public ThemeWords[] theme_words;
    }

    static Record[] records;
    static Record[] specials = Array.Empty<Record>();
    static ThemeWords[] themeWords = Array.Empty<ThemeWords>();

    /// <summary>Brief 32: the Halloween specials (101 the witch, 102 the jack-o'-lantern), outside the wave cursor.</summary>
    public static Record[] Specials
    {
        get
        {
            if (records == null) Load();
            return specials;
        }
    }

    public static Record Special(string locomotion)
    {
        foreach (Record r in Specials)
            if (r.locomotion == locomotion) return r;
        return null;
    }

    /// <summary>Brief 29: the shared call-out keywords of a theme (brief 28's transcript feeds the fast path).</summary>
    public static string[] WordsFor(string theme)
    {
        if (records == null) Load();
        foreach (ThemeWords t in themeWords)
            if (t.theme == theme) return t.words ?? Array.Empty<string>();
        return Array.Empty<string>();
    }

    /// <summary>The creatures in bestiary order (id 1 first). Empty when the file could not be read.</summary>
    public static Record[] Records
    {
        get
        {
            if (records == null) Load();
            return records;
        }
    }

    public static int Count => Records.Length;

    /// <summary>Path of the JSON for this platform (a jar: URL on Android).</summary>
    public static string SourcePath => Path.Combine(Application.streamingAssetsPath, FileName);

    /// <summary>(Re)load from StreamingAssets. Returns the record count.</summary>
    public static int Load()
    {
        records = Array.Empty<Record>();
        string json = ReadText(SourcePath);
        if (string.IsNullOrEmpty(json))
        {
            Debug.LogError("Bestiary: could not read " + SourcePath + "; spawning the fallback soldier.");
            return 0;
        }
        try
        {
            BestiaryFile f = JsonUtility.FromJson<BestiaryFile>(json);
            if (f != null && f.creatures != null) records = f.creatures;
            if (f != null && f.specials != null) specials = f.specials;
            if (f != null && f.theme_words != null) themeWords = f.theme_words;
            
            // Brief 61: infer gender from names when not set
            foreach (Record r in records) if (string.IsNullOrEmpty(r.gender)) r.gender = InferGender(r.name);
            foreach (Record r in specials) if (string.IsNullOrEmpty(r.gender)) r.gender = InferGender(r.name);
        }
        catch (Exception e)
        {
            Debug.LogError("Bestiary: " + FileName + " does not parse: " + e.Message);
        }
        if (records.Length != 100) Debug.LogWarning("Bestiary: " + records.Length + " records (expected 100).");
        return records.Length;
    }

    static string ReadText(string path)
    {
        if (Application.platform != RuntimePlatform.Android) // Android: a jar URL inside the APK
            return File.Exists(path) ? File.ReadAllText(path) : null;
        using (UnityWebRequest req = UnityWebRequest.Get(path))
        {
            UnityWebRequestAsyncOperation op = req.SendWebRequest();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!op.isDone && Time.realtimeSinceStartup < deadline) { }
            return req.result == UnityWebRequest.Result.Success ? req.downloadHandler.text : null;
        }
    }

    /// <summary>Brief 61: infer gender from name (female indicators: -a ending, Mother, Sister, Widow, Wife, Lady, Greta, Moll, etc).</summary>
    static string InferGender(string name)
    {
        if (string.IsNullOrEmpty(name)) return "male";
        string lower = name.ToLowerInvariant();
        // Female indicators
        string[] femaleWords = { "mother", "sister", "widow", "wife", "lady", "maiden", "crone", "witch", "miss", "nell", "marit", "greta", "moll" };
        foreach (string w in femaleWords) if (lower.Contains(w)) return "female";
        // Male titles
        string[] maleWords = { "captain", "father", "brother", "sir", "lord", "master", "king", "baron", "hangman", "deserter" };
        foreach (string w in maleWords) if (lower.Contains(w)) return "male";
        // -a ending often female in English names
        if (name.EndsWith("a") || name.EndsWith("ette")) return "female";
        // Default male (most ghost names are male in the corpus)
        return "male";
    }

    /// <summary>"#rrggbb" to a colour; fallback when missing or malformed.</summary>
    public static Color Hex(string hex, Color fallback)
    {
        return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c) ? c : fallback;
    }

    /// <summary>
    /// The 31 archetypes onto the 9 base body glbs in Assets/Art (blender/build_bodies.py). Used when a
    /// creature's own Creatures/NNN.glb is not in the project yet. Grouped by the parts-map base family.
    /// </summary>
    public static string BaseBody(string archetype)
    {
        switch (archetype)
        {
            // figure_stout
            case "seafarer": return "blob";      // bloated drowned
            case "labourer": return "squat";
            case "craftsman": return "squat";
            case "soldier": return "hood";       // the original soldier silhouette
            case "giant": return "tall";
            // figure_lean
            case "felon": return "tall";
            case "scholar": return "tall";
            case "performer": return "tall";
            case "wayfarer": return "tall";
            case "charred": return "skull";      // burnt to the bone
            case "buried": return "skull";
            case "specimen": return "spindly";
            // figure_gown
            case "goodwife": return "hood";
            case "gentry": return "crowned";
            case "frozen_maiden": return "hood";
            case "dinner_lady": return "squat";
            // figure_child
            case "child": return "hood";
            // robed
            case "cleric": return "crowned";     // mitre
            case "crone": return "spindly";      // hunched
            // gaunt
            case "starveling": return "spindly";
            // skeletal
            case "skeleton": return "skull";
            case "bone_organ": return "skull";
            // wrapped
            case "wrapped": return "tall";
            case "beast_mummy": return "horned";
            // split_pair
            case "split_body": return "horned";
            // crawler
            case "crawler": return "crawler";
            // maggot, lump, mound
            case "infested": return "blob";
            case "assemblage": return "blob";
            case "grave_mound": return "squat";
            // tree, wraith
            case "tree": return "horned";        // branches
            case "banshee": return "hood";
            case "witch": return "hood";
            case "lantern": return "blob";
            default: return "hood";
        }
    }
}
