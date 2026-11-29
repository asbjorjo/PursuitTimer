# PursuitTimer
## Projects

- `PursuitTimer` is the MAUI app for Android and iOS.
- `PursuitTimer.Core` holds the models and logic that don't need MAUI controls or device APIs: timing sessions, split colours, session history and settings storage.
- `PursuitTimer.Tests` holds the xUnit tests for `PursuitTimer.Core`.

## Running the tests

The tests need only the .NET SDK, not the MAUI workloads:

```
dotnet test --project PursuitTimer.Tests
```

The Tests workflow runs them on every pull request and push to master. It publishes nothing.
