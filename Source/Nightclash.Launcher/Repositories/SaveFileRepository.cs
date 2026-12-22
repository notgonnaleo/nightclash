using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Nightclash.Launcher.Models;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// The content of a Nightreign save file: who owns it and its characters. Works on bytes in memory only, never on the disk.
/// A file has 14 encrypted parts: 0 to 9 are the character slots, 10 has the owner and the list of the load screen.
/// Every method throws InvalidDataException on a file that is damaged or is not a save.
/// </summary>
public static class SaveFileRepository
{
    // Shared by the methods below.
    private const int EntryCount = 14;
    private const int SlotCount = 10;
    private const int ListEntry = 10;
    private const int OwnerOffset = 8;
    private const int NameBytes = 32;

    // The list of the load screen: one byte per slot (1 = there is a character), then one block per slot that starts with the name.
    private const int UsedSlotsOffset = 0x1958;
    private const int ListBlocksOffset = 0x1962;
    private const int ListBlockSize = 0x290;

    // Every part ends with its MD5 checksum and 12 more bytes. The first 4 bytes are not in the checksum.
    private const int ChecksumStart = 4;
    private const int ChecksumFromEnd = 28;

    /// <summary>
    /// The longest name a character can have.
    /// </summary>
    public const int LongestName = 16;

    /// <summary>
    /// The Steam ID the save belongs to.
    /// </summary>
    public static ulong GetOwner(byte[] save)
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(GetEntry(save, ListEntry).Data.AsSpan(OwnerOffset));
    }

    /// <summary>
    /// The characters the load screen shows. A deleted character is not one of them, even while its data is still in the slot.
    /// </summary>
    public static List<SaveCharacter> GetCharacters(byte[] save)
    {
        byte[] list = GetEntry(save, ListEntry).Data;
        List<SaveCharacter> characters = [];
        for (int slot = 0; slot < SlotCount; slot++)
        {
            if (list[UsedSlotsOffset + slot] == 1)
            {
                string name = Encoding.Unicode.GetString(list, ListBlocksOffset + slot * ListBlockSize, NameBytes).Split('\0')[0];
                characters.Add(new SaveCharacter { Slot = slot, Name = name });
            }
        }
        return characters;
    }

    /// <summary>
    /// The save with one more character, copied from another save into the first free slot. The other characters stay as they are.
    /// </summary>
    public static byte[] AddCharacter(byte[] save, byte[] otherSave, int otherSlot)
    {
        byte[] newSave = (byte[])save.Clone();
        SaveEntry list = GetEntry(newSave, ListEntry);
        int slot = list.Data.AsSpan(UsedSlotsOffset, SlotCount).IndexOf((byte)0);
        if (slot < 0)
        {
            throw new InvalidDataException("All 10 character slots are taken. Delete a character in the game first.");
        }

        SaveEntry character = GetEntry(newSave, slot);
        SaveEntry otherCharacter = GetEntry(UpdateOwner(otherSave, GetOwner(save)), otherSlot);
        if (character.Data.Length != otherCharacter.Data.Length)
        {
            throw new InvalidDataException("This save is from another version of the game.");
        }
        otherCharacter.Data.CopyTo(character.Data, 0);
        UpdateEntry(newSave, character);

        SaveEntry otherList = GetEntry(otherSave, ListEntry);
        otherList.Data.AsSpan(ListBlocksOffset + otherSlot * ListBlockSize, ListBlockSize)
            .CopyTo(list.Data.AsSpan(ListBlocksOffset + slot * ListBlockSize));
        list.Data[UsedSlotsOffset + slot] = 1;
        UpdateEntry(newSave, list);
        return newSave;
    }

    /// <summary>
    /// The save with another name for this character: in the slot itself, and in the list of the load screen.
    /// </summary>
    public static byte[] UpdateName(byte[] save, int slot, string name)
    {
        byte[] newSave = (byte[])save.Clone();

        SaveEntry character = GetEntry(newSave, slot);
        UpdateNameAt(character.Data, GetSlotNameOffset(character.Data), name);
        UpdateEntry(newSave, character);

        SaveEntry list = GetEntry(newSave, ListEntry);
        UpdateNameAt(list.Data, ListBlocksOffset + slot * ListBlockSize, name);
        UpdateEntry(newSave, list);
        return newSave;
    }

    /// <summary>
    /// The save for another Steam account: the game refuses a save that belongs to someone else.
    /// </summary>
    public static byte[] UpdateOwner(byte[] save, ulong steamId)
    {
        const ulong FirstSteamId = 0x0110000100000000;
        const ulong LastSteamId = 0x01100001FFFFFFFF;

        // An empty owner is all zeros, and replacing it would write over every empty place of the save.
        ulong owner = GetOwner(save);
        if (owner < FirstSteamId || owner > LastSteamId)
        {
            throw new InvalidDataException("This save has no valid Steam owner.");
        }

        byte[] oldOwner = new byte[8];
        byte[] newOwner = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(oldOwner, owner);
        BinaryPrimitives.WriteUInt64LittleEndian(newOwner, steamId);

        byte[] newSave = (byte[])save.Clone();
        for (int index = 0; index < EntryCount; index++)
        {
            // The owner is written in many places of the file.
            SaveEntry entry = GetEntry(newSave, index);
            Span<byte> rest = entry.Data.AsSpan(ChecksumStart, entry.Data.Length - ChecksumFromEnd - ChecksumStart);
            int found = rest.IndexOf(oldOwner);
            while (found >= 0)
            {
                newOwner.CopyTo(rest[found..]);
                rest = rest[(found + newOwner.Length)..];
                found = rest.IndexOf(oldOwner);
            }
            UpdateEntry(newSave, entry);
        }
        return newSave;
    }

    /// <summary>
    /// Opens every part, so a damaged file throws here and never reaches the game.
    /// </summary>
    public static void CheckSave(byte[] save)
    {
        for (int index = 0; index < EntryCount; index++)
        {
            GetEntry(save, index);
        }
    }

    private static SaveEntry GetEntry(byte[] save, int index)
    {
        const int HeaderSize = 64;
        const int EntryHeaderSize = 32;

        if (save.Length < HeaderSize + EntryCount * EntryHeaderSize
            || !save.AsSpan(0, 4).SequenceEqual("BND4"u8)
            || ReadUInt32(save, 12) != EntryCount)
        {
            throw new InvalidDataException("This file is not a Nightreign save.");
        }

        int header = HeaderSize + index * EntryHeaderSize;
        uint size = ReadUInt32(save, header + 8);
        uint offset = ReadUInt32(save, header + 16);
        if (size < 64 || size % 16 != 0 || (long)offset + size > save.Length)
        {
            throw new InvalidDataException("This save is damaged.");
        }

        byte[] iv = save.AsSpan((int)offset, 16).ToArray();
        using Aes aes = GetCipher();
        byte[] data = aes.DecryptCbc(save.AsSpan((int)offset + 16, (int)size - 16), iv, PaddingMode.None);
        if (!data.AsSpan(data.Length - ChecksumFromEnd, 16).SequenceEqual(GetChecksum(data)))
        {
            throw new InvalidDataException("This save is damaged.");
        }
        return new SaveEntry { Offset = (int)offset, Iv = iv, Data = data };
    }

    private static void UpdateEntry(byte[] save, SaveEntry entry)
    {
        GetChecksum(entry.Data).CopyTo(entry.Data, entry.Data.Length - ChecksumFromEnd);
        using Aes aes = GetCipher();
        aes.EncryptCbc(entry.Data, entry.Iv, PaddingMode.None).CopyTo(save, entry.Offset + 16);
    }

    private static byte[] GetChecksum(byte[] data)
    {
        return MD5.HashData(data.AsSpan(ChecksumStart, data.Length - ChecksumFromEnd - ChecksumStart));
    }

    /// <summary>
    /// The key is the same in every copy of the game.
    /// </summary>
    private static Aes GetCipher()
    {
        Aes aes = Aes.Create();
        aes.Key = [0x18, 0xf6, 0x32, 0x66, 0x05, 0xbd, 0x17, 0x8a, 0x55, 0x24, 0x52, 0x3a, 0xc0, 0xa0, 0xc6, 0x09];
        return aes;
    }

    /// <summary>
    /// Where a slot keeps its character's name: after the inventory, whose items have different sizes.
    /// </summary>
    private static int GetSlotNameOffset(byte[] slot)
    {
        const int InventoryOffset = 0x14;
        const int InventoryItems = 5120;
        const int NameAfterInventory = 0x94;

        int offset = InventoryOffset;
        for (int item = 0; item < InventoryItems; item++)
        {
            offset += (ReadUInt32(slot, offset) & 0xf0000000) switch
            {
                0x80000000 => 88,
                0x90000000 => 16,
                0xc0000000 => 80,
                0 or 0xb0000000 => 8,
                _ => throw new InvalidDataException("This character cannot be renamed: its data is not what the launcher knows."),
            };
        }
        offset += NameAfterInventory;

        // A last check that this is the right place: a number that never goes over 3065 sits at a fixed distance.
        if (ReadUInt32(slot, offset + 0x5b8) > 3065)
        {
            throw new InvalidDataException("This character cannot be renamed: its data is not what the launcher knows.");
        }
        return offset;
    }

    private static void UpdateNameAt(byte[] data, int offset, string name)
    {
        Span<byte> field = data.AsSpan(offset, NameBytes);
        field.Clear();
        Encoding.Unicode.GetBytes(name, field);
    }

    private static uint ReadUInt32(byte[] bytes, int offset)
    {
        if (offset > bytes.Length - 4)
        {
            throw new InvalidDataException("This save is damaged.");
        }
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
    }
}
