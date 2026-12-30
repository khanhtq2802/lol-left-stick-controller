# LOL Left Stick Controller

Small Windows app for League of Legends with WASD movement on the left stick of an Xbox controller. Each left click centers the left stick for 40 ms, then it goes back to where you really hold it.

> **Risk:** this app changes your input automatically, to get around the attack speed penalty while moving. That may break the rules of Riot Games and can get your account suspended. Read the [Terms of Service](https://www.riotgames.com/en/terms-of-service) and decide for yourself. The app does not touch the game or its files, and does not try to hide from Vanguard.

## Install

1. Install [LOL Hub](https://github.com/khanhtq2802/lol-hub).
2. Click `Install` next to LOL Left Stick Controller. If it is not in the list: `Add another app`, `khanhtq2802/lol-left-stick-controller`.
3. The first time, the app offers to install two drivers by [Nefarius](https://github.com/nefarius), which are in the package. Say yes, and yes to the questions of Windows. Restart Windows if a setup asks for it.
4. Connect the controller before you start the game. If the game was already open, reconnect the controller.

There is nothing to set up in HidHide, the app does that. It needs Windows 10 version 1803 or newer, 64-bit.

## Settings

In LOL Hub, under `Settings`:

- `Time in the center (ms)`: 1 to 1000, default 40
- `Install the drivers`: only when one is missing

| Status | Meaning |
| --- | --- |
| Running | The controller is connected and works |
| Waiting for a controller | Connect or turn on the controller |
| Running, but games also see the real controller | HidHide is missing, click `Install the drivers` |
| ViGEmBus is not installed | Click `Install the drivers` |
| Close the HidHide window, or restart Windows... | HidHide can only be used by one program at a time, or needs a restart after its setup |

## How it works

`real controller -> this app -> virtual Xbox 360 controller -> game`

- The mouse click is only read, never blocked or delayed. The stick is centered about 2 ms after it.
- The time counts from the press. Holding the button centers the stick once, a new press starts the time again.
- Buttons, triggers, the right stick and rumble are passed on. The Xbox button is not.
- While the app runs, the real controller is hidden from other programs. When the app closes, it is shown again, unless you hid it yourself in HidHide. Reconnect it if a game doesn't see it.

Limits:

- One controller at a time, and only controllers that work as an Xbox controller (XInput).
- Programs that read controllers with `Windows.Gaming.Input`, like Chrome, may still see the real one.
- If the app is ended by force, the controller stays hidden until the app has run and closed again.
- Uninstalling the app leaves the drivers. Remove them in `Settings > Apps > Installed apps`.

## Development

Requires Node >= 18 and Windows. The app is C#, compiled with the compiler that comes with Windows. There is nothing to `npm install`.

```sh
# compile to dist/app (downloads the driver setups, checked against their SHA-256)
npm run build

# test with a fake controller and mouse, needs ViGEmBus
npm test

# build the package for the hub (dist/LOL-Left-Stick-Controller-<version>-hub.zip)
npm run release
```

To publish: raise the version in `package.json`, run `npm run release`, and make a GitHub release tagged `v<version>` with the zip. The hub only finds releases with that file.

`static/ViGEmClient.dll` is the x64 build from [vgamepad](https://pypi.org/project/vgamepad/) 0.2.0. The licenses of ViGEmClient, ViGEmBus and HidHide are in `licenses`.
