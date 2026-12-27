using System.Xml.Linq;
using Nightclash.Gfx.Models;
using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// The game's common menu textures (01_common), the ones that are always in memory.
/// </summary>
internal static class CommonTextures
{
    /// <summary>
    /// The size of each one, by name.
    /// </summary>
    public static Dictionary<string, TextureSize> GetSizes(string menuDir)
    {
        var sizes = new Dictionary<string, TextureSize>();
        foreach (BinderFile layout in BND4.Read(Path.Combine(menuDir, "01_common_h.sblytbnd.dcx")).Files)
        {
            using var stream = new MemoryStream(layout.Bytes.ToArray());
            foreach (XElement part in XDocument.Load(stream).Root!.Elements("SubTexture"))
            {
                sizes[Path.GetFileNameWithoutExtension((string)part.Attribute("name")!)] = new TextureSize
                {
                    Width = (int)part.Attribute("originalWidth")!, // some are stored at half their size
                    Height = (int)part.Attribute("originalHeight")!,
                };
            }
        }
        return sizes;
    }
}
