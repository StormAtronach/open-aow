# iOS prototype

The game on SDL3 under UIKit. This project is not in `OpenAow.slnx`, because it needs the `ios`
workload.

Build and install in the booted simulator:

```sh
export DOTNET_ROOT=~/.dotnet PATH=~/.dotnet:$PATH
dotnet build src/Ios -r iossimulator-arm64
xcrun simctl install booted artifacts/bin/Aow.Ios/debug_iossimulator-arm64/Aow.Ios.app
```

The app reads the game from `Documents/GameData` in its container. Until the import screen
exists, copy an installed game there:

```sh
container=$(xcrun simctl get_app_container booted io.github.int19h.OpenAoW data)
mkdir -p "$container/Documents/GameData"
rsync -a --exclude '*.exe' --exclude '*.dll' --exclude '*.dpl' --exclude '*.DPL' ~/aow/ "$container/Documents/GameData/"
xcrun simctl launch --console-pty booted io.github.int19h.OpenAoW
```

Saves, settings and the log go to `Library/Application Support/OpenAoW` in the container.
