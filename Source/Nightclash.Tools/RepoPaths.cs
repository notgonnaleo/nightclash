namespace Nightclash.Tools;

public static class RepoPaths
{
    // The repository root is the first folder, going up from `start`, that holds .git (a folder, or a file in a worktree).
    public static string FindRoot(string start)
    {
        DirectoryInfo? dir = new(start);
        while (dir is not null)
        {
            string git = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException($"no repository root (.git) above {start}");
    }
}
