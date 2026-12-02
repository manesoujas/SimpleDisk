namespace SimpleDisk.Core.Enums;

/// <summary>
/// Physical or logical storage bus reported by Windows for a detected volume.
/// </summary>
public enum StorageBusKind
{
    Unknown = 0,
    Nvme = 1,
    Sata = 2,
    Usb = 3,
    Sd = 4,
    Scsi = 5,
    Raid = 6,
    Network = 7,
    Optical = 8,
    Virtual = 9
}
