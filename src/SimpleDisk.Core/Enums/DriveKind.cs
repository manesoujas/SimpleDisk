namespace SimpleDisk.Core.Enums;

/// <summary>
/// Classification of a storage volume based on physical and bus characteristics.
/// </summary>
public enum DriveKind
{
    Internal = 0,
    Removable = 1,
    External = 2,
    Network = 3,
    Optical = 4
}

