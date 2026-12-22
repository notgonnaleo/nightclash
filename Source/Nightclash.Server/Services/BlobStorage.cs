namespace Nightclash.Server.Services;

/// <summary>
/// Where the uploaded files are kept on disk: a Docker volume on the server, mounted at /app/blobs (CLOUD.md §2).
/// </summary>
public static class BlobStorage
{
    /// <summary>
    /// The folder of the uploads. The setting is Blobs:Directory; a relative one is read from the app's own folder.
    /// </summary>
    public static string GetDirectory(IConfiguration config, IWebHostEnvironment env)
    {
        string directory = config["Blobs:Directory"]
            ?? throw new InvalidOperationException("Blobs:Directory is not set (user secrets locally, env var on the server)");
        return Path.GetFullPath(directory, env.ContentRootPath);
    }
}
