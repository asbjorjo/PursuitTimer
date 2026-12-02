# PursuitTimer
## Projects

- `PursuitTimer` is the MAUI app for Android and iOS.
- `PursuitTimer.Core` holds the models and logic that don't need MAUI controls or device APIs: timing sessions, split colours, session history, settings storage and the VeloTime live timing feed.
- `PursuitTimer.Tests` holds the xUnit tests for `PursuitTimer.Core`.
- `PursuitTimer.UITests` holds Android UI tests that use Appium. See [its README](PursuitTimer.UITests/README.md).

## Running the tests

The tests need only the .NET SDK, not the MAUI workloads:

```
dotnet test --project PursuitTimer.Tests
```

The Tests workflow runs them on every pull request and push to master. It publishes nothing.

The Android UI tests run on an emulator through the UI Tests workflow, which you start by hand from the Actions tab.

## Releasing

See [RELEASING.md](RELEASING.md) for the alpha, beta and release tracks.
