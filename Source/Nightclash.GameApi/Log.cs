namespace Nightclash.GameApi;

/// <summary>
/// The mod's log file, <c>nightclash.log</c> next to the DLL. Any thread may call it.
/// It never throws: a failed log line must never take the game down.
/// </summary>
public static class Log
{
    static readonly object _lock = new();
    static readonly Queue<string> recent = new();
    static string? _path;

    /// <summary>Starts a fresh log next to the mod's DLL.</summary>
    public static void InitNextToDll() => Init(Game.Native.DllDirectory());

    /// <summary>Starts a fresh log in <paramref name="directory"/>. Lines written before this are dropped.</summary>
    public static void Init(string directory)
    {
        _path = Path.Combine(directory, $"nightclash-{LabInstanceTag()}{Guid.NewGuid()}.log");
        try
        {
            File.WriteAllText(_path, ""); // a fresh log every time the game starts
        }
        catch
        {
            // the file may be locked; Write keeps appending to it
        }
    }

    /// <summary>
    /// "i2-" in a Nightclash Lab instance (nclab writes nightclash-lab.txt, "&lt;n&gt; &lt;steam id&gt;", next to the instance's exe), "" otherwise:
    /// each instance's log is then named after it.
    /// </summary>
    static string LabInstanceTag()
    {
        try
        {
            string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
            string marker = Path.Combine(exeDir ?? "", "nightclash-lab.txt");
            if (exeDir is null || !File.Exists(marker))
                return "";
            string first = File.ReadAllText(marker).Split(' ', '\n')[0].Trim();
            return int.TryParse(first, out int n) && n is >= 1 and <= 9 ? $"i{n}-" : "";
        }
        catch
        {
            return ""; // never let the log's name stop the mod
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Error(string message) => Write("ERROR", message);

    public static string[] Recent()
    {
        lock (_lock)
            return recent.ToArray();
    }

    static void Write(string level, string message)
    {
        if (_path is null) return;
        try
        {
            lock (_lock)
            {
                string line = $"{DateTime.Now:HH:mm:ss.fff} {level} {message}";
                if (!message.StartsWith("players:", StringComparison.Ordinal))
                {
                    if (recent.Count == 100)
                        recent.Dequeue();
                    recent.Enqueue(line);
                }
                File.AppendAllText(_path, line + "\n");
            }
        }
        catch
        {
            // a failed log line must never take the game down
        }
    }
}
