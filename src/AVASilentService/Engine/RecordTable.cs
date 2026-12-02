namespace AVASilentService.Engine;

public record RecordEntry(string Initials, int Tons, int Ships, int Scenario, int Level, bool Lost);

/// <summary>
/// The ten best patrols by tonnage sunk, kept in the user's application-data folder. A fresh table starts with a few
/// made-up patrols to beat, the way arcade machines shipped.
/// </summary>
public class RecordTable
{
    public const int Size = 10;
    public const int InitialsLength = 3;

    private static readonly string DefaultFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AVASilentService");

    private readonly string _folder;
    private string TablePath => Path.Combine(_folder, "records.txt");
    private readonly List<RecordEntry> _entries = [];

    public RecordTable(string? folder = null) => _folder = folder ?? DefaultFolder;

    public IReadOnlyList<RecordEntry> Entries => _entries;
    public int Best => _entries.Count > 0 ? _entries[0].Tons : 0;
    public string LastInitials { get; private set; } = "AAA";

    private static readonly RecordEntry[] Defaults =
    [
        new("ACE", 62000, 9, 3, 2, false), new("SUB", 48500, 7, 3, 1, false), new("SKP", 39000, 6, 3, 1, true),
        new("XO ", 31000, 5, 1, 1, false), new("COB", 24500, 4, 2, 1, false), new("NAV", 18000, 3, 1, 0, false),
        new("TDC", 12500, 2, 2, 0, false), new("FSH", 8000, 2, 1, 0, true), new("AVA", 6000, 1, 0, 0, false),
        new("DUD", 2500, 1, 1, 0, false),
    ];

    public static RecordTable Load(string? folder = null)
    {
        var table = new RecordTable(folder);
        try
        {
            if (File.Exists(table.TablePath))
            {
                foreach (var line in File.ReadAllLines(table.TablePath))
                {
                    if (line.StartsWith("#last ")) { table.LastInitials = Clean(line[6..]); continue; }
                    var p = line.Split('|');
                    if (p.Length == 6 && int.TryParse(p[1], out int tons) && int.TryParse(p[2], out int ships)
                        && int.TryParse(p[3], out int scenario) && int.TryParse(p[4], out int level))
                        table._entries.Add(new RecordEntry(Clean(p[0]), tons, ships, scenario, level, p[5] == "1"));
                }
            }
            else table._entries.AddRange(Defaults);
        }
        catch
        {
            table._entries.Clear();
            table._entries.AddRange(Defaults);
        }
        table._entries.Sort((a, b) => b.Tons.CompareTo(a.Tons));
        return table;
    }

    public bool Qualifies(int tons) => tons > 0 && (_entries.Count < Size || tons > _entries[^1].Tons);

    /// <summary>Adds a patrol and returns its place (0 = top), or −1 if it didn't make the table.</summary>
    public int Insert(string initials, int tons, int ships, int scenario, int level, bool lost)
    {
        if (!Qualifies(tons)) return -1;
        int index = _entries.FindIndex(e => tons > e.Tons);
        if (index < 0) index = _entries.Count;
        _entries.Insert(index, new RecordEntry(Clean(initials), tons, ships, scenario, level, lost));
        if (_entries.Count > Size) _entries.RemoveRange(Size, _entries.Count - Size);
        LastInitials = Clean(initials);
        return index;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var lines = new List<string> { $"#last {LastInitials}" };
            lines.AddRange(_entries.Select(e => $"{e.Initials}|{e.Tons}|{e.Ships}|{e.Scenario}|{e.Level}|{(e.Lost ? 1 : 0)}"));
            string temp = TablePath + ".tmp";
            File.WriteAllLines(temp, lines);
            File.Move(temp, TablePath, overwrite: true);
        }
        catch
        {
            // A read-only home folder just means the table isn't remembered.
        }
    }

    private static string Clean(string initials)
    {
        var chars = initials.ToUpperInvariant().Where(c => InitialsEntry.Alphabet.Contains(c)).Take(InitialsLength).ToArray();
        return new string(chars).PadRight(InitialsLength, ' ');
    }
}
