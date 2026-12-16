# Privacy

Command Palette for TickTick is free, open source software by Mihir Gohad. It has no server, no account of its own, no analytics and no telemetry.

## What it stores on your PC

In the extension's data folder:

- `focus_log.json`: every focus session (start, end, mode, your note, upload state).
- `running.json`: the session in progress.
- `settings.json`: your TickTick API token, quick note list and timer options.

Nothing is stored elsewhere.

## What it sends, and where

It talks only to TickTick (`api.ticktick.com`), using the API token you provide:

- **Finished sessions:** start and end time, mode and note, uploaded as a TickTick focus record.
- **A check for an existing record** in the same time range, so a session is not uploaded twice.
- **A request for the names of your lists**, to fill the quick note menu.

Your token is sent only to `api.ticktick.com`, as an `Authorization` header. It is never logged. Nobody else receives your data.

TickTick handles the data you send it under [its own privacy policy](https://ticktick.com/about/privacy).

## Clipboard

The quick note button and **Add note** command briefly put `^<list name>` on the clipboard to paste it into TickTick, then put your previous text back. Clipboard contents are not stored or sent anywhere.

## Your control

Delete the token from the settings page to disconnect. Uninstalling the extension removes everything it stored on your PC.

## Contact

Open an issue on the project's GitHub page.
