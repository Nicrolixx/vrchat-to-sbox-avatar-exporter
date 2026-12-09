# Avatar servers

Instead of writing an avatar into an s&box project, the exporter can send it to an **avatar server**: a web service
a game uses so that players see each other's avatars without having their files. The avatar travels as one
[bundle](bundle-format.md). This page explains how to upload from the window and from the command line, what is kept
on your machine, and which requests the exporter makes, for who writes a server.

The exporter does not come with a server, and what a server does with a bundle (who may download it, how it is
protected) is the server's business. Checked on 2026-12-09 against one server on the same machine, through the
command line; the window's Avatar server tab was compiled but its buttons were not clicked.

## Before you upload

- A bundle is the whole avatar. Whoever runs the server can read it.
- Only upload what you may share: an avatar or an asset you bought usually comes with a licence that says where it
  can go.

## From the window

Tools > VRChat to s&box > Export Avatar, tab **Avatar server**.

1. **Server address.** `https://...`. Plain `http://` is only accepted for a server on your own machine
   (`http://localhost:8080`).
2. **Link this Unity to my account.** The window shows a code such as `ABCD-EFGH`. Type it in the game, with the
   console command the game has for linking an exporter. The window notices by itself and shows which player it is
   linked as. You do this once per server and per machine.
3. **Upload as.** A new avatar, or one of yours that this export becomes the next version of. The window remembers
   the last choice for each avatar name.
4. **Name players see** and **Who may wear it** (private: only you; public: anyone who has its number).
5. **Export and upload.** The report ends with the avatar's number: that is what you give the game to wear it.
   Unless "Take a picture of the avatar" is off, a 512×512 JPEG picture of the avatar is sent after it, for the
   game's menus. A server that refuses the picture leaves a warning; the avatar is uploaded all the same.

The bundle is written to the Unity project's `Temp` folder and deleted as soon as the upload ends, whether it
worked or not.

## From the command line

```
Unity.exe -batchmode -projectPath <unity project> -executeMethod VRChatToSbox.BatchExport.Run
    -avatarScene "Assets/Scene.unity" -avatarObject "Avatar name" -avatarServer https://avatars.example.org
    [-avatarServerAvatar <number> | new] [-avatarVisibility private|public] [-avatarServerName "Name players see"]
```

The upload uses the link made in the window for that address, or the token in the `VRCHAT_TO_SBOX_SERVER_TOKEN`
environment variable when it is set. Exporting the same avatar name again replaces the avatar it was last uploaded
as; `-avatarServerAvatar new` makes a new one. The other arguments are in [Command line](command-line.md).

## What is kept on your machine

In Unity's editor preferences (the registry on Windows), never in the project:

| Key | Content |
| --- | --- |
| `VRChatToSbox.Server.Url` | The last address typed |
| `VRChatToSbox.Server.Token.<address>` | The upload token for that server |
| `VRChatToSbox.Server.Player.<address>` | The SteamID the server said the token belongs to |
| `VRChatToSbox.Server.Avatar.<address>\|<name>` | The avatar a name was last uploaded as |

The token is a password for uploading as you: it is stored as plain text there, like other editor preferences.
**Unlink** in the window deletes it and tells the server to forget it. The exporter never asks for, sees or stores a
Steam login.

## The requests the exporter makes

For who writes a server. JSON is camelCase; errors are `{"error": "<code>", "message": "<text shown to the
person>"}` with a 4xx status. The exporter never follows redirects.

| Request | Sent | Expected answer |
| --- | --- | --- |
| `GET /v1/info` | | `{name, bundleVersion, maxBundleBytes}`. The exporter refuses a server whose `bundleVersion` is not the one it writes (1) |
| `POST /v1/link/start` | | `{code, poll}`: `code` is shown to the person, `poll` is kept |
| `POST /v1/link/poll` | `{poll}` | `{status: "waiting"}` until the player typed the code in the game, then once `{status: "linked", token, steamId}`. Asked every 2 seconds |
| `GET /v1/avatars/mine` | `Authorization: Bearer <token>` | `{avatars: [{id, name, visibility, version, size, disabled, disabledReason, triangles}]}` |
| `POST /v1/avatars?name=&visibility=` | The token; the bundle as the raw body (`application/octet-stream`) | The new avatar, same fields |
| `PUT /v1/avatars/{id}?name=&visibility=` | The same | The avatar, with its next version |
| `PUT /v1/avatars/{id}/thumbnail` | The token; the picture as the raw body (`image/jpeg`, 512×512) | Anything 2xx. Sent after each upload; it replaces the picture before |
| `DELETE /v1/sessions/current` | The token | Anything: the token is forgotten |

Error codes the exporter treats specially: `no_session` (the link ran out or was undone: it asks to link again) and
`no_avatar` on a `PUT` to a remembered avatar from the command line (the avatar was deleted since: it uploads a new
one).

The linking is a device-code flow on purpose: the game is where the player is already signed in, so the exporter
needs no account system of its own and the server needs no web page.
