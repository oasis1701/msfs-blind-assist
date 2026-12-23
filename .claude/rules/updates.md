---
paths:
  - "MSFSBlindAssist/Services/Update*.cs"
  - "MSFSBlindAssist/Services/AppVersion.cs"
  - "MSFSBlindAssist/Services/SemanticVersion.cs"
  - "MSFSBlindAssist/Services/ReleaseNotesHtml.cs"
  - "MSFSBlindAssist/Forms/Settings/UpdatesPanel.cs"
  - "MSFSBlindAssistUpdater/**"
  - ".github/workflows/*.yml"
  - "tests/MSFSBlindAssist.Tests/**/*UpdateCandidate*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*UpdatesPanel*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SemanticVersion*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*AppVersion*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*ReleaseNotes*.cs"
  - "MSFSBlindAssist/Forms/UpdateAvailableForm.cs"
  - "MSFSBlindAssist/Settings/UpdateChannel.cs"
  - "MSFSBlindAssist/Services/StartupDataCheck.cs"
  - "MSFSBlindAssist/Forms/StartupDataDialog.cs"
  - "tests/MSFSBlindAssist.Tests/**/*StartupDataCheck*.cs"
  - "tools/LayoutBundle/**"
  - "tests/MSFSBlindAssist.Tests/LayoutBundler*.cs"
---
# Updates and release channels rules

Loaded when Claude reads matching code. Background: docs/updates.md. Full text of each rule: docs/invariants/updates.md.

- [UPD-1] The rolling preview tag must NEVER begin with `v`: `release.yml` triggers on `tags: ['v*']`, so a `v…-pre.N` tag publishes a duplicate full release. Full: docs/invariants/updates.md#upd-1
- [UPD-2] Every `git describe --tags --abbrev=0` in a workflow must carry `--match 'v*'`: the `preview` tag lives on `main`, so an unscoped lookup returns it instead of the previous release and silently truncates the release notes. Full: docs/invariants/updates.md#upd-2
- [UPD-3] `generate_release_notes` must stay FALSE in `preview.yml`: GitHub's generated list compares against the previous tag, which after the force-push is `preview` itself. Full: docs/invariants/updates.md#upd-3
- [UPD-4] Version comparison and display must read `AssemblyInformationalVersion` (via `Services/AppVersion.cs`), NEVER `AssemblyVersion`, which cannot carry a pre-release identifier. Full: docs/invariants/updates.md#upd-4
- [UPD-5] Pre-release identifiers compare NUMERICALLY, not lexically (`pre.10 > pre.9`), and a release outranks a pre-release of the same version (`8.0.1 > 8.0.1-pre.42`), which lets a real release supersede every preview. Full: docs/invariants/updates.md#upd-5
- [UPD-6] The preview channel must stay a SUPERSET (highest of pre-releases AND releases) — never narrow it to pre-releases only, or a pilot is offered nothing between a release being cut and the next merge. Full: docs/invariants/updates.md#upd-6
- [UPD-7] The automatic startup update check must stay SILENT on failure and when up to date — only the menu item reports those. Full: docs/invariants/updates.md#upd-7
- [UPD-8] The rolling preview's version travels in the release NAME (`Preview build <version>`), never the fixed `preview` tag; `UpdateCandidateSelector.ResolveVersion` falls back from tag to name, or every preview is an unparseable candidate. Full: docs/invariants/updates.md#upd-8
- [UPD-9] The startup data check (`StartupDataCheck`) shows its dialog on EVERY launch while the navigation database or location data is missing, silenced only by the Updates tab's "Check for missing data when the app starts"; never remember a dismissal; run it before the update check so the dialogs never stack, and skip that check while its download runs. Full: docs/invariants/updates.md#upd-9
- [UPD-10] `release.yml` and `preview.yml` fetch the layouts store's `layouts` branch (repo in secret `LAYOUTS_REPO`, key `LAYOUTS_DEPLOY_KEY`) and run `LayoutBundler` before the zip; a failed fetch, a known module with no layout or a file that does not load fails the run, never a ZIP without layouts or a warning. `LayoutBundlerWorkflowTests` pins it. Full: docs/invariants/updates.md#upd-10
- [UPD-11] `release.yml` and `preview.yml` run `LayoutBundle --a350-display` before the zip: `A350ComponentBundler` takes the store's `a350-display/<contract version>/` and loads it as the app does; a missing or unloadable one fails the run. Store a new contract version's component BEFORE merging the change to it. `LayoutBundlerA350ComponentTests` pins it. Full: docs/invariants/updates.md#upd-11
