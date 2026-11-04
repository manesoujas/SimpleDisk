using FluentAssertions;
using SimpleDisk.Core.Cleanup;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Core.Tests;

public sealed class Phase4To8CoreSafetyTests
{
    private readonly ProtectedPathPolicy _policy = new();

    [Theory]
    [InlineData(@"C:\Users\Alice\Downloads\..\..\Windows\System32\cmd.exe")]
    [InlineData(@"c:\windows\system32\drivers\etc\hosts")]
    [InlineData(@"C:\Windows.\System32\kernel32.dll")]
    [InlineData(@"C:\PROGRA~1\Common Files\test.dll")]
    [InlineData(@"C:\PROGRA~2\App\app.exe")]
    [InlineData(@"C:\PROGRA~3\Microsoft\data.dat")]
    [InlineData(@"D:\SYSTEM~1\restore.dat")]
    [InlineData(@"\\?\C:\Windows\Temp\file.tmp")]
    [InlineData(@"\\?\UNC\localhost\c$\Windows\System32\ntdll.dll")]
    [InlineData(@"C:/Program Files/Vendor/app.exe")]
    [InlineData(@"E:\$Recycle.Bin\S-1-5-21\item.txt")]
    [InlineData(@"C:\Users\Alice\AppData\Roaming\Microsoft\Credentials\cred.bin")]
    [InlineData(@"C:\Users\Alice\.ssh\id_ed25519")]
    public void ProtectedPathPolicy_ShouldBlockAllPathTricksAndShortNames(string trickyPath)
    {
        _policy.IsProtected(trickyPath).Should().BeTrue($"path '{trickyPath}' targets a protected location");
    }

    [Fact]
    public void ProtectedPathPolicy_PropertyTest_GeneratedProtectedSubpathsAreAlwaysBlocked()
    {
        string[] protectedRoots =
        [
            @"C:\Windows",
            @"C:\Program Files",
            @"C:\Program Files (x86)",
            @"C:\ProgramData\Microsoft",
            @"C:\System Volume Information",
            @"D:\$Recycle.Bin",
            @"C:\Recovery"
        ];

        string[] suffixes =
        [
            @"sub\file.txt",
            @"..\Windows\regedit.exe",
            @"deep\nested\folder\item.bin",
            @"trailing.\space \file.dll"
        ];

        foreach (var root in protectedRoots)
        {
            foreach (var suffix in suffixes)
            {
                var combined = Path.Combine(root, suffix);
                _policy.IsProtected(combined).Should().BeTrue($"generated path '{combined}' is under protected root '{root}'");
            }
        }
    }

    [Fact]
    public void KeeperSuggestionPolicy_ShouldPreferDocumentsOverDownloadsAndCopySuffix()
    {
        var now = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        var candidates = new List<DuplicateFileCandidate>
        {
            new(
                @"C:\Users\Alice\Downloads\Budget - Copy (1).xlsx",
                "Budget - Copy (1).xlsx",
                @"C:\Users\Alice\Downloads",
                102400,
                now.AddMinutes(-10),
                FileCategory.Documents,
                0,
                1,
                false,
                string.Empty),
            new(
                @"C:\Users\Alice\Documents\Finance\Budget.xlsx",
                "Budget.xlsx",
                @"C:\Users\Alice\Documents\Finance",
                102400,
                now,
                FileCategory.Documents,
                0,
                1,
                false,
                string.Empty)
        };

        var assigned = KeeperSuggestionPolicy.AssignKeeper(candidates);

        assigned.Should().HaveCount(2);
        assigned.Count(c => c.IsSuggestedKeeper).Should().Be(1);

        var keeper = assigned.Single(c => c.IsSuggestedKeeper);
        keeper.FullPath.Should().Be(@"C:\Users\Alice\Documents\Finance\Budget.xlsx");
        keeper.KeeperReason.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(RiskLevel.Review)]
    [InlineData(RiskLevel.Caution)]
    public void Recommendation_ReviewAndCaution_CanNeverBePreselectedByDefault(RiskLevel risk)
    {
        var rec = new Recommendation(
            id: "rec-1",
            ruleId: "rule.test",
            title: "Test Recommendation",
            category: "Test",
            risk: risk,
            files:
            [
                new RecommendationFileItem(@"C:\Temp\a.tmp", "a.tmp", @"C:\Temp", 1024, DateTime.UtcNow)
            ],
            reason: "Plain English reason",
            impactIfRemoved: "Plain English impact",
            isReversible: true,
            suggestedAction: SuggestedCleanupAction.MoveToRecycleBin,
            preselectedByDefault: true);

        rec.PreselectedByDefault.Should().BeFalse();
    }

    [Fact]
    public void CleanupPlan_ConfirmByUser_EnforcesCautionAndPermanentDeleteInvariants()
    {
        var drive = new DriveDescriptor
        {
            VolumeId = "VOL-1",
            Label = "OS",
            RootPath = @"C:\",
            FileSystem = "NTFS",
            TotalBytes = 100_000_000,
            FreeBytes = 50_000_000,
            Kind = DriveKind.Internal,
            IsWritable = true,
            IsReadOnly = false,
            IsLocked = false,
            HasRecycleBin = true,
            SupportsHardLinks = true
        };

        var cautionPlan = new CleanupPlan(
            Guid.NewGuid(),
            drive,
            [
                new CleanupActionItem(
                    @"C:\Users\Alice\Old.bak",
                    "Old.bak",
                    4096,
                    DateTime.UtcNow.Ticks,
                    CleanupActionType.MoveToRecycleBin,
                    "rec-1",
                    "rule.backup",
                    "Backup file",
                    RiskLevel.Caution)
            ],
            isDryRun: false);

        var actWithoutCautionConfirm = () => cautionPlan.ConfirmByUser(confirmCautionItems: false);
        actWithoutCautionConfirm.Should().Throw<InvalidOperationException>();

        cautionPlan.ConfirmByUser(confirmCautionItems: true);
        cautionPlan.IsConfirmedByUser.Should().BeTrue();

        var permDeletePlan = new CleanupPlan(
            Guid.NewGuid(),
            drive,
            [
                new CleanupActionItem(
                    @"C:\Users\Alice\Temp\a.tmp",
                    "a.tmp",
                    1024,
                    DateTime.UtcNow.Ticks,
                    CleanupActionType.PermanentDelete,
                    "rec-2",
                    "rule.temp",
                    "Temp file",
                    RiskLevel.Safe)
            ],
            isDryRun: false);

        var actWithoutDeleteToken = () => permDeletePlan.ConfirmByUser(true, "wrong");
        actWithoutDeleteToken.Should().Throw<InvalidOperationException>();

        permDeletePlan.ConfirmByUser(true, "DELETE");
        permDeletePlan.IsConfirmedByUser.Should().BeTrue();
    }
}
