namespace SimpleDisk.Core.Enums;

/// <summary>
/// Time-since-modification or time-since-access age buckets for storage analysis.
/// </summary>
public enum FileAgeBucket
{
    Under30Days = 0,
    Days30To90 = 1,
    Days90To365 = 2,
    Over1Year = 3
}

