# Releasing PursuitTimer

Pull requests can be tried as alphas before merging. Every merge to master is
built once and goes to open beta testers. A release promotes that same build to the stores' production listings, and only after you
approve it.

| Track | Play | Apple | How it gets there |
| --- | --- | --- | --- |
| Alpha (internal) | Internal app sharing link | TestFlight internal group | From a pull request, after you approve each store |
| Beta (open) | Open testing (`beta`) | TestFlight internal group and *Public beta* | Automatically, on every merge to master |
| Release | Production | App Store | **Release Production**, then **Release Go Live** |

Versions come from Nerdbank.GitVersioning: `1.6.<commits>`, the same on both
stores. Beta and release tag the commit (`beta/1.6.70`, `v1.6.70`), so the
release knows which build to take. To start 1.7, change `version` in
`version.json`.

All runs are under **Actions** in GitHub. Each has a `dry_run` box that checks
everything with the stores and changes nothing.

**Nothing reaches a store without your approval, store by store.** Every job
that uploads to or releases in a store runs in its own GitHub environment and
waits until you approve it (open the run, **Review deployments**):

| | Play | Apple |
| --- | --- | --- |
| Alpha | `alpha-play` | `alpha-testflight` |
| Beta | `beta-play` | `beta-testflight` |
| Release and Go Live | `release-play` | `release-app-store` |

If an environment is missing or has no required reviewer, the run refuses to
publish to that store (and stops before building), instead of letting GitHub
run the job unprotected.

## Alpha

Open a pull request. **Release Alpha** runs the unit tests, then waits with two
jobs, **Alpha Play** and **Alpha TestFlight**. In the PR's checks, open the run
and use **Review deployments** to approve one store or both; nothing is built
until you do. A newer push to the PR cancels a run that is still waiting.

- **Play:** the build goes to internal app sharing, and the run posts its install
  link on the PR. Testers open the link on a device where internal app sharing
  is turned on (Play Store app → Settings → About → tap *Play Store version*
  seven times to enable developer options, then turn on *Internal app sharing*).
- **Apple:** the build goes to TestFlight with build number `0.<PR>.<run>`, and
  the internal group gets it once Apple has processed it.

Alpha builds are never promoted; merging builds the beta again from master.
Pull requests from forks and from Claude's branches (`claude/*`) don't get
alphas. If `alpha-play` or `alpha-testflight` is missing or has no required
reviewer, no alpha is built at all.

## Beta

Merge to master. Merge only what you are happy to show public testers.
Merges that only change CI (`.github/`), the store lanes and listing text
(`fastlane/`), tests or docs don't make a beta; the next app change ships them
along. Run **Release Beta** by hand to make one anyway.

**Release Beta** runs the unit tests, then waits for your approval per store
(`beta-play`, `beta-testflight`). Each approved store gets a signed build:
Android to Play open testing, iOS to TestFlight. Once both are done it tags
`beta/<version>`. Play reviews
it, usually within hours. TestFlight's internal group gets it once Apple has
processed it; *Public beta* gets it after Beta App Review, which takes about a
day for the first build of each version and usually minutes after that. Both
stores email you when it's live.

Release notes come from a GitHub Release named `v<version>` if you drafted one,
otherwise from GitHub's generated list of pull requests merged since the
previous beta. A heading `## Norsk` starts the Norwegian text; otherwise both
languages get the same notes.

If merges come quickly, only the newest waiting one is built. To redo one store,
run **Release Beta** by hand on master with `stores` set to `android` or `ios`.

## Release

1. Optional: draft or edit the GitHub Release `v<version>` with the release
   notes, as for beta.
2. Run **Release Production**. Leave `version` empty for the newest beta.
   - It first takes new store screenshots from the released commit (about
     45 minutes). `screenshots_run` reuses an earlier Store Screenshots run;
     `skip_screenshots` keeps the ones the stores have.
   - It then waits for approval, per store. Open the run, look at the
     `store-screenshots` artifact, and approve `release-play` and
     `release-app-store`.
   - Play gets the production release with the screenshots and the listing text
     in `fastlane/metadata/android`. Apple gets a new App Store version with the
     screenshots and `fastlane/metadata/ios`, submitted for review with manual
     release.
3. Wait for both approvals (Play: usually hours; Apple: often 1 to 2 days).
   Nothing goes live yet: Apple holds the version, and Play holds it under
   managed publishing.
4. Run **Release Go Live** and approve `release-app-store`. It releases the App
   Store version and publishes the GitHub Release `v<version>`. Then open Play
   Console, go to **Publishing overview**, and press **Publish changes**:
   managed publishing has no API.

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

- **Beta:** revert the change on master; the next beta replaces the build. In a
  hurry, pause the open test in Play Console or expire the build in TestFlight.
- **Production:** neither store can take back a release. Fix forward: merge the
  fix, let it reach beta, and release it. While Apple review is pending
  you can still withdraw the submission in App Store Connect.

## One-time setup

- GitHub **Settings → Environments**: `alpha-play`, `alpha-testflight`,
  `beta-play`, `beta-testflight`, `release-play` and `release-app-store`, each
  with you as required reviewer. The old `production` environment is no longer
  used.
- Play Console **Setup → Internal app sharing**: allow the uploads and add the
  testers who may download them.
- Play Console **Publishing overview → Managed publishing** turned on.
- TestFlight: internal group with automatic distribution, external group
  *Public beta* (or set the repository variable `TESTFLIGHT_EXTERNAL_GROUP`),
  and **Test Information** filled in.
- Secrets used: `PLAYSTORE_PASS`, `APPSTORE_SERVICE_ACCOUNT`,
  `CERTIFICATES_P12_BASE64`, `CERTIFICATES_P12_PASSWORD`, `APPSTORE_ISSUER_ID`,
  `APPSTORE_KEY_ID`, `APPSTORE_PRIVATE_KEY`.
- Live timing subscriptions: the repository variables `REVENUECAT_GOOGLE_KEY`
  (`goog_…`) and `REVENUECAT_APPLE_KEY` (`appl_…`), RevenueCat's public SDK
  keys, go into alpha builds. A build without its key sells nothing and keeps
  live timing locked. RevenueCat needs the entitlements `live_timing` and
  `live_coach`, and a current offering with the packages `rider_monthly`,
  `rider_yearly`, `coach_monthly` and `coach_yearly`. The coach products also
  grant `live_timing`. Locally, pass `-p:RevenueCatKey=<key>`; RevenueCat's
  Test Store key works in Debug builds only.
