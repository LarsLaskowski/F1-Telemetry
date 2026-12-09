# Result for issue #727: session detection in the desktop tools uses the 23-byte header for F1 2020 to 2022

I did not write `plan.md`, because this is a patch. The orchestrator should write this report verbatim to `specs/issue-727/result.md` with `squad-notes.py ... result --agent-id <id>`. I wrote no file and created no decision record.

## Tier
**`patch`**: the fix is three wrong constant references in one switch, plus one switch arm removed that never changes the outcome (proof below). There is no new logic, dependency or schema change. With the one test below, the diff is about 28 of the 30 changed lines `PATCH_MAX_LINES` allows.

**Security areas touched: none.** `F1Server.Shared/DetectSessionData.cs` is not in any security area of `.squad/project.md`.
- The "File writes" area lists `FileFunctions.cs` and the folder renaming, and neither changes.
- The packet parser in `F1Server.Core` is not touched. Its own length check (`PacketToXBase.HasValidPacketLength`) still bounds what is read; `IsSessionFileSize` only decides which files get parsed at all.
- Folder names come from the track lookup tables and the existing name cleanup, both unchanged.

This makes it `patch`, not `patch/security`.

The request named one issue, so there was no Triage grouping to confirm.

## Verified facts (checked by reading the code)
1. **The bug is confirmed.** `DetectSessionData.IsSessionFileSize` (lines 140–142) adds `ConstData.F12019HeaderSize` (23) to the 2020, 2021 and 2022 Session sizes. `ConstData.cs` sets `F12020HeaderSize`, `F12021HeaderSize` and `F12022HeaderSize` to 24.
2. **The spec sizes match the samples.** The game specs give Session packets of 251 bytes (2020, `docs/F1 2020 Telemetry.md`:122), 625 (2021, :153) and 632 (2022, :155). The samples in `F1Server.Tests/SampleData` have the same sizes: `F1-2020-Session.packet` 251, `F1-2021-Session.packet` 625, `F1-2022-Session.packet` 632. The code expects 250, 624 and 631, so these Session packets are never found.
3. **The other versions are already right:**
   - 2019: 23 + 126 = 149, the spec's size (`docs/F1 2019 Telemetry.md`:120).
   - 2023: 29 + 615 = 644 (`F1-2023-Session.packet`).
   - 2024 and 2025: 29 + 724 = 753 (`F1-2024-ShanghaiSprint-Session.packet`, `F1-2025-Session.packet`).
   - 2026: 29 + 897 = 926 (`F1-2026-Session.packet`).
   - Note that `F1-2024-Session.packet` is 1024 bytes, not the spec size, so it is not used for 2024.
4. **Removing the 2018 arm changes no outcome.** For 2018, `PacketToSessionData.GetExpectedPayloadSize` returns 0 and its version switch falls to `_ => null`. So a 147-byte 2018 file was parsed but could never give a session, and nothing threw. With the arm gone, `_ => false` skips the file. `DetectSession()` still returns false and `LastError` stays empty. 2018 is also unsupported everywhere else (record 0007, `docs/areas/telemetry-ingestion.md`:66).
5. **Who is affected.** Both callers pass the version read from the first packet file: `F1ReplayClient/MainWindow.xaml.cs`:314 and `F1SessionFolderRename/FolderRenameProcessor.cs`:113.
6. **Not yet confirmed (the Tester confirms on the unfixed head):** that the 2023–2026 samples, including `F1-2024-ShanghaiSprint-Session.packet`, are detected today. The 2025 sample already is, through the existing `DetectSessionDetectsSessionAmongMultipleFiles` test.

## Exact edits
**E1. `F1Server.Shared/DetectSessionData.cs`, `IsSessionFileSize`:** delete line 138 (`2018 => fileSize == 147,`) and change lines 140–142 to:
```csharp
                   2020 => fileSize == ConstData.F12020SessionSize + ConstData.F12020HeaderSize,
                   2021 => fileSize == ConstData.F12021SessionSize + ConstData.F12021HeaderSize,
                   2022 => fileSize == ConstData.F12022SessionSize + ConstData.F12022HeaderSize,
```
The method goes from 15 lines to 14, so no method-length rule is at risk.

**E2 (the one extra test, written by `squad-tester` before E1).** Add this method to `F1Server.Tests/Shared/DetectSessionDataTests.cs`, after `DetectSessionWithManyFilesFindsSessionWithoutCorruption`, inside `#region Methods`. The test reads the sample in place: detection only reads it, so no temporary copy is needed.
```csharp

    /// <summary>
    /// Verifies that a Session packet of the size its game version's specification gives is detected
    /// </summary>
    /// <param name="gameVersion">Game version of the recording</param>
    /// <param name="fileName">Session packet sample of that game version</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(2020, "F1-2020-Session.packet")]
    [DataRow(2021, "F1-2021-Session.packet")]
    [DataRow(2022, "F1-2022-Session.packet")]
    [DataRow(2023, "F1-2023-Session.packet")]
    [DataRow(2024, "F1-2024-ShanghaiSprint-Session.packet")]
    [DataRow(2025, "F1-2025-Session.packet")]
    [DataRow(2026, "F1-2026-Session.packet")]
    public void DetectSessionSpecificationSizedSessionPacketIsDetected(int gameVersion, string fileName)
    {
        var detector = new DetectSessionData([Path.Combine("SampleData", fileName)], gameVersion);

        Assert.IsTrue(detector.DetectSession() && detector.SessionData is not null, $"The F1 {gameVersion} Session packet should be detected!");
    }
```
- **Expected on the unfixed head:** the 2020, 2021 and 2022 rows fail and 2023–2026 pass. The orchestrator confirms this as in step 5; the passing rows settle fact 6.
- **Line budget:** about 21 test lines plus 7 production lines. If the stamp counts more than 30, drop the 2023 and 2026 rows first.
- **No 2019 row:** there is no 2019 Session sample in `SampleData`, and no new one is planned.

## Acceptance criteria
- **AC1:** For each game version 2020–2026, a recording whose Session packet file has the size its spec gives (header of that version + Session payload: 251, 625, 632, 644, 753, 753, 926 bytes) is detected: `DetectSession()` returns true and `SessionData` is set. Covered by E2's seven rows.
- **AC2:** The size expected for 2019 stays 149 bytes (23 + 126). Checked by the Reviewer reading E1: the 2019 line is unchanged.
- **AC3:** A game version with no case in the switch (2018 included) is skipped without parsing. `DetectSession()` returns false, as before. Checked by the Reviewer reading E1, with fact 4 showing the outcome is the same. The existing `DetectSessionNoMatchingFileReturnsFalse` test still covers the no-match path.

**Existing tests:** the three tests in `DetectSessionDataTests` use version 2025 with sizes E1 does not change, so they stay as they are. No test calls a changed signature, because no signature changes.

## Gates
Production code changes, so step 7 runs *Format check*, *Analyzer gate*, *Test with coverage* and *Coverage gate* (*Gates of a patch*). E2 covers the changed lines.

## Documentation updates
None needed:
- `docs/areas/desktop-tools.md` already states the intended behavior: session details are shown, and a folder is renamed, "when … a Session packet is found". It lists no versions or sizes.
- My search of `docs/ARCHITECTURE.md`, `docs/areas/*.md` and `README.md` for "Session packet" and "session detection" found nothing about the desktop tools' version handling.
- The repository has no changelog. The release-notes label (`bug`) goes on the PR (pull request template).

## Options considered
1. **Use the right header constant per version (chosen).** It is the smallest fix and matches each version's spec.
2. **Take the expected size from `PacketHeader.HeaderSize` and the session parser's `GetExpectedPayloadSize`.** One source of truth, but it means a new public API in `F1Server.Core`, which is logic beyond a patch, for a table that changes once a year.

## Related observation (no linked issue proposed)
`DetectSessionData` never fills `SessionDataInfo.AiDifficulty`, and `MainWindow.xaml.cs`:324 copies it. But no XAML binds `ContextViewData.AiDifficulty`, so users never see it. It is dead data, not a visible defect.

RESULT: DONE
