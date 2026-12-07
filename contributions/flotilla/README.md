# Flotilla Import Test 0.1.11 — review candidate

Independent test changes to [Harry149/Flotilla](https://github.com/Harry149/Flotilla), based on public commit `5063b958edc88bf0ad83a9dff8a365c827a594bb`. This is a review handoff, with original attribution retained. It does not claim full parity with official 1.3.3 or replace Harry's upstream release.

## Download and review

- [App ZIP: executable + English/Turkish start guides](../../packages/flotilla-import-test/0.1.11/Flotilla-ImportTest-0.1.11-Easy-Start.zip)
- [Matching source ZIP](../../packages/flotilla-import-test/0.1.11/Flotilla-ImportTest-0.1.11-source-CC-BY-NC.zip)
- [Browse the source](source/)
- [Short, plain-language changelog](Flotilla-0.1.11-Author-Changelog-Short.txt)
- [Detailed cumulative changelog](Flotilla-0.1.11-Author-Changelog.txt)
- [Cumulative patch against the upstream commit](Flotilla-ImportTest-0.1.11.patch)
- [Test notes and limitations](Flotilla-ImportTest-0.1.11-Test-Notes.txt)
- [Package checksums](../../packages/flotilla-import-test/0.1.11/SHA256SUMS.txt)

On GitHub's ZIP file page, choose **Download raw file**. Extract All, close any older test instance, and run `Flotilla.ImportTest.exe`. No separate .NET installation is needed to run the app. Test versions share their own settings/profiles; the regular app remains separate. Both still change the same UBOAT setup and Steam subscriptions.

Changes include Workshop import/drive routing and repair, retained unresolved imports, profile previews/copying, Hidden/Off/On controls, protected bulk removal, filters, folder shortcuts, collaborator names and creator-refresh errors/retry, and clearer tour/backup explanations. Private player logs, saves, settings and local app data are excluded.

## Build

Requires Windows and the .NET 10 SDK. From this directory:

```powershell
dotnet publish source/src/Flotilla/Flotilla.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Run each test project in `source/tests` using `dotnet run --project <project-path> -c Release`. All seven suites passed for the release: 449 assertions, including the saved live WWRadio contributor-panel check. The creator fixture suite normally runs 18 checks; its additional saved-page check requires the optional HTML-file argument. New destructive-operation coverage uses temporary fixtures and simulated Steam; live bulk deletion and launcher refresh are not fully validated.

## Rights and remaining work

Landomatic's original contributions in this distribution are licensed under [CC BY-NC 4.0](LICENSE-CC-BY-NC-4.0.txt). The notice explains the visible credit requirement and the scope of the license. Earlier MIT grants remain in effect for copies released under those terms.

The inspected upstream commit does not contain a project license. Its README includes instructions for compiling an executable to share, but does not specify general modified-version distribution terms. No new license is asserted over Harry's original code. Third-party components retain their own terms; this handoff is not a grant of rights from their authors.

Legacy disabled Steam entries may appear as Hidden; automatic conversion remains unfinished. Profiles save enabled lists, not full Hidden/Off snapshots. General creator-name search is planned. Incoming `#setting` lines are detected but not applied; this does not establish which official releases generate them. Existing sharing infrastructure is retained. Steam rate limiting may temporarily prevent contributor lookup.

The MP boat-resume report remains an investigation. No MP fix or change to Cache/Temp/Data Sheets cleanup is included.
