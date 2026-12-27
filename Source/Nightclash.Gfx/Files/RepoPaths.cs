namespace Nightclash.Gfx.Files;

/// <summary>
/// Where this repository is on this PC.
/// </summary>
public static class RepoPaths
{
    /// <summary>
    /// The repository's root: the first folder, going up from `start`, that holds .git (a folder, or a file in a worktree).
    /// </summary>
    public static string FindRoot(string start)
    {
        DirectoryInfo? folder = new(start);
        while (folder != null)
        {
            string git = Path.Combine(folder.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
            {
                return folder.FullName;
            }
            folder = folder.Parent;
        }
        throw new DirectoryNotFoundException($"no repository root (.git) above {start}");
    }
}
