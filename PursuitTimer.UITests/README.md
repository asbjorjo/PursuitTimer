# Android UI tests

These tests drive the real app on an Android emulator or device through
[Appium](https://appium.io). They find controls by their `AutomationId`.

## Run them on GitHub

Start the **UI Tests** workflow by hand from the Actions tab. It builds a Debug
APK, boots an emulator, and uploads the test results and the Appium log. It
publishes nothing.

## Run them locally

1. Install Appium and the Android driver, then start the server:

   ```
   npm install -g appium
   appium driver install uiautomator2
   appium
   ```

2. Start an emulator, or connect a device with USB debugging on.

3. Build a Debug APK that runs without fast deployment:

   ```
   dotnet build PursuitTimer -c Debug -f net11.0-android -p:EmbedAssembliesIntoApk=true -p:AndroidPackageFormat=apk
   ```

4. Run the tests with the APK's path:

   ```
   PURSUITTIMER_APK=PursuitTimer/bin/Debug/net11.0-android/me.veloti.pursuittimer-Signed.apk dotnet test --project PursuitTimer.UITests
   ```

Appium installs the APK with its data cleared, so the tests start from a fresh
app. They change the target and colours in Setup, and add and delete sessions
in History.

Without `PURSUITTIMER_APK` or a running Appium server the tests are skipped.
Set `PURSUITTIMER_UITESTS_REQUIRED=1` to make them fail instead, as the
workflow does. `APPIUM_URL` points at a server other than `http://127.0.0.1:4723`.

## Store screenshots

`StoreScreenshots` is not a test: it takes the Play Store screenshots. It is
skipped unless `PURSUITTIMER_SCREENSHOTS` names a folder to save them in. It
loads believable pursuit sessions (250 m and 200 m tracks) into the app's files,
then saves Timing (landscape, on target and too slow), Summary, History and
Settings. `PURSUITTIMER_UITEST_LOCALE` sets the device language, such as
`nb-NO` or `en-US` (the default).

On GitHub, start the **Store Screenshots** workflow by hand. It runs on a phone,
a 7" tablet and a 10" tablet emulator, and on a 6.9" iPhone and a 13" iPad
simulator, in Norwegian and English. It uploads one `store-screenshots`
artifact laid out as fastlane expects (`play/<locale>/images/<device>Screenshots`
and `appstore/<locale>/<device>-*.png`). Nothing is uploaded to either store.

On iOS only the store screenshots run, not the tests. Set
`PURSUITTIMER_PLATFORM=ios`, `PURSUITTIMER_APP` to a Debug `.app` built for the
simulator (`dotnet build PursuitTimer -c Debug -f net11.0-ios -r iossimulator-arm64`)
and `PURSUITTIMER_IOS_UDID` to a booted simulator, with Appium's `xcuitest`
driver installed.

Locally, with Appium and an emulator running as above:

```
PURSUITTIMER_APK=PursuitTimer/bin/Debug/net11.0-android/me.veloti.pursuittimer-Signed.apk \
PURSUITTIMER_UITEST_LOCALE=nb-NO PURSUITTIMER_SCREENSHOTS=$PWD/screenshots \
dotnet test --project PursuitTimer.UITests --filter-class PursuitTimer.UITests.StoreScreenshots
```

`adb` on the path puts the status bar in demo mode (09:41, full battery).
