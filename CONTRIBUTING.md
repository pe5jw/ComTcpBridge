# Contributing

Thanks for helping out! Issues and pull requests are welcome.

## Before you start

- For bigger changes, open an issue first so we can agree on the approach.
- The project is a small .NET 8 WinForms app. See the project layout in the [README](README.md).

## Building

On Windows with the .NET 8 SDK installed:

```
build.bat
```

Close a running ComTcpBridge first, otherwise the exe is locked. A successful build needs com0com
installed only to *run* the app, not to compile it.

## Pull requests

- Keep changes focused; one topic per pull request.
- Describe how you tested it: Windows version, com0com version and what the bridge was connected to.
- UI text, log messages and comments are in English.
- By contributing you agree that your contribution is licensed under the [MIT License](LICENSE).

## Releases

Pushing a tag such as `v1.0.1` makes GitHub Actions build the exe and publish it as a release.
