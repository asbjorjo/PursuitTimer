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
