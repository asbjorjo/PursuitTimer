# Releasing PursuitTimer

Every version is built once, on master, and the same build then moves through
three tracks. Nothing reaches open testers or the stores' production listings
without a run you start yourself.

| Track | Play | Apple | How it gets there |
| --- | --- | --- | --- |
| Alpha (internal) | Internal testing | TestFlight internal group | Automatically, on every merge to master |
| Beta (open) | Open testing (`beta`) | TestFlight group *Public beta* | **Release Beta**, started by hand |
| Release | Production | App Store | **Release Production**, then **Release Go Live** |

Versions come from Nerdbank.GitVersioning: `1.6.<commits>`, the same on both
stores. Each step tags the commit (`alpha/1.6.62`, `beta/1.6.62`, `v1.6.62`), so
the next step knows which build to take. To start 1.7, change `version` in
`version.json`.

All runs are under **Actions** in GitHub. Each has a `dry_run` box that checks
everything with the stores and changes nothing.

## Alpha

Merge to master. **Release Alpha** runs the unit tests, builds the signed apps,
uploads them to Play internal testing and TestFlight, and tags `alpha/<version>`.
Internal testers get the build once the stores have processed it, usually within
an hour.

## Beta

1. Optional: draft a GitHub Release named `v<version>` with the release notes.
   Without one, GitHub's generated list of merged pull requests is used. A
   heading `## Norsk` starts the Norwegian text; otherwise both languages get
   the same notes.
2. Run **Release Beta**. Leave `version` empty for the newest alpha.

Play moves the build to open testing (Google reviews it, usually within hours).
TestFlight gives it to *Public beta* and submits it for Beta App Review, which
takes about a day for the first build of each version; later builds of the same
version usually go out within minutes. Both stores email you when it's live.

Play only keeps the newest build on internal testing, so the build you promote
must be the newest alpha.

## Release

1. Optional: edit the GitHub Release draft `v<version>`, as for beta.
2. Run **Release Production**. Leave `version` empty for the newest beta.
   - It first takes new store screenshots from the released commit (about
     45 minutes). `screenshots_run` reuses an earlier Store Screenshots run;
     `skip_screenshots` keeps the ones the stores have.
   - It then waits for approval. Open the run, look at the `store-screenshots`
     artifact, and approve the `production` deployment.
   - Play gets the production release with the screenshots and the listing text
     in `fastlane/metadata/android`. Apple gets a new App Store version with the
     screenshots and `fastlane/metadata/ios`, submitted for review with manual
     release.
3. Wait for both approvals (Play: usually hours; Apple: often 1 to 2 days).
   Nothing goes live yet: Apple holds the version, and Play holds it under
   managed publishing.
4. Run **Release Go Live**. It releases the App Store version and publishes the
   GitHub Release `v<version>`. Then open Play Console, go to
   **Publishing overview**, and press **Publish changes**: managed publishing has
   no API.

To redo only one store, for example after an App Store rejection, run the same
workflow with `stores` set to `android` or `ios`.

## Store listing text

The listing text lives in `fastlane/metadata`. Edit it in a pull request; the
next release uploads it to both stores.

- `shared/en` and `shared/no` hold what both stores use: `description.txt`
  (max 4000 characters), `subtitle.txt` (Play's short description and the App
  Store subtitle, max 30 characters) and the privacy, support and marketing URLs.
  English goes to Play en-GB and en-US and App Store en-GB; Norwegian goes to
  Play no-NO and App Store no.
- `android/<language>` keeps Play-only fields: `title.txt` (*Pursuit Timer*) and
  `video.txt`.
- `ios/<locale>` keeps App Store-only fields: `name.txt` (*Velo PursuitTimer*),
  `keywords.txt` and `promotional_text.txt`, plus `copyright.txt` and the
  categories at the top level.

A release stops if a shared text is over a store's limit. If you changed a
listing in a console, run **Pull Store Metadata**. It opens a pull request with
the stores' current text folded into the shared layout, and lists any place
where the two stores' text differs, so you can choose which to keep.

## Rolling back

- **Beta:** promote an earlier build again with Release Beta, or remove testers'
  access in the consoles.
- **Production:** neither store can take back a release. Fix forward: merge the
  fix and take it through alpha, beta and release. While Apple review is pending
  you can still withdraw the submission in App Store Connect.

## One-time setup

- GitHub **Settings → Environments → `production`** with you as required reviewer.
- Play Console **Publishing overview → Managed publishing** turned on.
- TestFlight: internal group with automatic distribution, external group
  *Public beta* (or set the repository variable `TESTFLIGHT_EXTERNAL_GROUP`),
  and **Test Information** filled in.
- Secrets used: `PLAYSTORE_PASS`, `APPSTORE_SERVICE_ACCOUNT`,
  `CERTIFICATES_P12_BASE64`, `CERTIFICATES_P12_PASSWORD`, `APPSTORE_ISSUER_ID`,
  `APPSTORE_KEY_ID`, `APPSTORE_PRIVATE_KEY`.
