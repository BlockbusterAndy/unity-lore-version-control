# Lore Version Control for Unity

Commit, push and browse history in a [Lore](https://github.com/EpicGames/lore) repository without leaving the Unity Editor.

This is an unofficial tool. It is not made or endorsed by Epic Games or Unity.

## Screenshots

| Pending Changes | History |
| --- | --- |
| ![The Pending Changes tab: changed files with tick boxes, a comment box, and the selected file's changes in red and green](Documentation~/images/pending-changes.png) | ![The History tab: past commits at the top, the selected commit's files below, and the changes in one of them](Documentation~/images/history.png) |

## What you need

- Unity 6 (6000.0) or newer. Tested on 6000.6 and 6000.7, on Windows. macOS and Linux should work but haven't been tried.
- The Lore command-line program. Tested with version 0.16.0. Lore is still changing before its 1.0, so a newer version may need an update of this package.
- A Unity project inside a Lore repository. The project can be the repository's top folder or a folder in it.

## Install

1. In Unity, open **Window > Package Management > Package Manager** (**Window > Package Manager** in older versions).
2. Click **+**, choose **Install package from git URL…** and paste this:

   ```
   https://github.com/BlockbusterAndy/unity-lore-version-control.git#1.0.1
   ```

3. Open **Tools > Lore Version Control**.

Unity needs [Git](https://git-scm.com) installed to use a link like this. The `#1.0.1` keeps you on that version; to update, install again with a newer number from the [changelog](CHANGELOG.md).

## Use

**Pending Changes** lists every changed file. An asset and its `.meta` file share one row, so they are always committed together.

1. Untick the files you don't want in this commit.
2. Type what you changed.
3. Click **Commit & Push**, or **Commit** to save it on your computer and push later.

Click a file to see its text changes. Right-click it to open it, find it, or undo its changes. Undoing asks first, because your edits are lost.

**History** shows the last 200 commits with their files and changes. "Not pushed" marks the ones the server doesn't have yet.

If the server can't be reached you can still commit. Push once it is back.

## What it doesn't do

Get newer commits from the server, switch branches, merge, or lock files. The window tells you when the server has newer commits; use `lore` in a terminal or Lore Desktop to get them.

## If something goes wrong

- **"The Lore command-line program was not found":** install Lore, or click **Find lore.exe…** and pick it. The window looks in PATH, `~/.local/bin` and `~/bin`.
- **"No commit identity configured":** the server went away while you were committing. Click **Refresh**, then **Commit** again to save the commit on your computer.
- **Unity keeps the PATH it was started with.** After installing Lore, restart Unity Hub and Unity, or use the Find button.

## Tests

`Tests/Editor` runs `lore` on throwaway repositories in the temp folder, never on your own. To see the tests in the Test Runner, add `"testables": ["com.blockbusterandy.lore-version-control"]` to `Packages/manifest.json`.

## Licence

MIT, see [LICENSE.md](LICENSE.md).
