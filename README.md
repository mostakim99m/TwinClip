# TwinClip

Copy text between an Android phone and a Windows PC. Direct on the same Wi-Fi, over the internet when away. No VPN and no account.

- **Alt+C** sends the selected text to the phone
- **Alt+V** pastes the phone's text on the PC

## Download

Get the newest files from **[Releases](../../releases/latest)**:

- `TwinClip-x.y.apk` for Android 8.0 or newer
- `TwinClip-Setup-x.y.exe` for Windows (installs for the current user), or `TwinClip-Portable-x.y.zip` to unzip and run

## Build

Every push to `main` builds both apps on GitHub Actions and publishes a release for the version in `VERSION` (two parts: 2.1, 2.2 … 2.9, 3.0). Only the last 5 releases are kept.

The Android signing key is not in the repository. Add these four repository secrets (**Settings › Secrets and variables › Actions**): `SIGNING_KEYSTORE_BASE64`, `SIGNING_STORE_PASSWORD`, `SIGNING_KEY_ALIAS`, `SIGNING_KEY_PASSWORD`. Without them the build still runs with a debug key, but nothing is released.

To build the PC app yourself, run `pc\build.bat`. It uses the C# compiler that ships with Windows (.NET Framework 4.8), so no SDK is needed.

## Connect

1. Install or unzip TwinClip on the PC and run it. It shows a QR code.
2. Install the APK on the phone and scan the code.
3. On the phone, open Settings and allow **Keep running in the background**.
4. Edit the quick settings panel and add the **Send to PC** tile.

## Free internet relay

Needed once, and only for use away from the same Wi-Fi. It runs on Cloudflare's free plan.

1. Open a free account at dash.cloudflare.com.
2. Go to **Workers & Pages > Create application > Import a repository** and choose this repository.
3. Set the project name to `setu-relay` and the root directory to `relay`, then **Save and Deploy**.
4. Put the address you get (`https://setu-relay.….workers.dev`) in TwinClip's Settings on the PC and press Save. The phone gets it by itself while connected.

Opening the address in a browser shows `setu relay ok` when it works.

## Security

The pairing code makes the AES-256 and HMAC-SHA256 keys, which stay on the two devices. The relay cannot read the text and does not store it. Keep the code secret, like a password.

## Limits

- Alt+C and Alt+V do not work inside programs that run as administrator. Windows blocks that.
- Copying on the phone alone does not send. Use the tile, **Send to PC** in the text selection menu, or Share. With the extra permission in Settings, Alt+V also tries to read the phone's clipboard. That part is experimental.
- Up to 200,000 characters at a time. Text only.

The app was first called Setu, so some internal names still say so. Changing them would break updates and pairing.

---

Developed by Mostakim Alam
