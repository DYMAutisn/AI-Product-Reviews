# AI Product Reviews for Software Inc.

An experimental Software Inc. DLL mod that uses an OpenAI-compatible Chat Completions endpoint to rewrite eligible in-game Product News articles and release-window media comments.

## Features

- In-game mod settings for endpoint, API key, model, model discovery and connection tests.
- Product News article selection, optional automatic handling, original-text backup and conservative restore.
- Separate prompt routing for release reviews, media previews, press reactions and release-window media comments.
- Embedded prompt defaults which are exported as editable local TXT files on first launch; existing user edits are not overwritten.
- OpenAI-compatible JSON handling without Unity `JsonUtility` for network request/response parsing.

## Important limits

- This is a beta mod. Back up saves before testing.
- The mod requires Software Inc.'s all-access confirmation because it stores local settings/prompts and sends requests to the endpoint the user configures.
- Never commit API keys, save files, generated prompt TXT files, compiled DLLs, game backups or Steam Workshop artifacts.
- Release-window text changes are presentation-only and do not alter the game's score calculation.
- The current implementation targets the locally tested Software Inc. beta 2.0.5 APIs and requires in-game verification after updates.

## Build

Run `build.ps1` on Windows after setting or accepting the default Software Inc. game path. The script compiles `Core`, `UI` and `Network`, embeds the five prompt defaults, and writes a DLL to `dist/AIReviewMod`.

## Prompts

The public default prompts are at the repository root and in `prompts/`. During a local build, root prompt files are embedded into the DLL. Edit the root files before building if changing defaults.

## Tests

`Tests/run-real-json-tests.ps1` runs offline protocol and JSON checks with transport doubles; it makes no real network requests.

## License

See [LICENSE](LICENSE).
