# xna-model-viewer: agent context

A desktop viewer for 3D models, made with MonoGame, on .NET and C#.
It opens a file at runtime, whatever its format, and shows one model at a time.

Path                            | Role
--------------------------------|----------------------------------------------------------------------------------------------
`src/ModelViewer/Loading`       | Reads a file with Assimp, finds its textures, goes through packs of models
`src/ModelViewer/Scene`         | Model in memory: nodes, parts, bones, animations. Needs no graphics device
`src/ModelViewer/Drawing`       | Camera, model, ground, background, text and key hints
`src/ModelViewer/ViewerGame.cs` | Reads the input and links the rest
`scripts/download_library.mjs`  | Downloads the free models into `library`, which git ignores
`test/ModelViewer.UnitTests`    | Tests, which never open a window

## Working rules

- **Every command runs in the foreground, and the agent waits for it.**
  No background command, no subagent, no fork, no parallel task, even for a long command, research or a read-only investigation.
- **The machine is left as it was found, apart from the intended changes.**
  What a check creates, a container, a process, a worktree, a scratch file, is removed whether it passes or fails.
- Linters are never run by an agent, and never imitated by hand: no `markdownlint`, no `yamllint`, no rewrapping a paragraph so a tool is quieter.
  The pipeline runs them, and the owner decides about every finding.
  Test commands are not linters.
- `neatmd` is a formatter, not a linter.
  If installed, as the npm package or in `~/repos/neatmd` (`node ~/repos/neatmd/bin/cli.js`),
  it runs with `--check` on every changed Markdown file,
  and each change it proposes is read: a right one is kept, a wrong one is reported as a neatmd issue instead of applied.
- Preserve existing comments and formatting when editing a file.
- If installed, the IstarCI daemon runs the pipeline on every commit by itself, so an agent never starts a run.
  `istarci wait` waits for the run of `HEAD` and prints the log of each job that failed, and the `pre-push` hook gates a push on it.
- Test before code when applicable: a regression test is seen failing for the stated reason before the fix.
- Commit only when asked, and **never push**.
  A commit goes on the current branch, and a feature branch is created only when a commit is asked for and the checkout is on `main`.
  A commit never names the agent (Claude, for example), so it has no `Co-Authored-By` line for it.
  Its first line is short and sums up the change, then an empty line, then the details.
- Shell scripts are `snake_case` and committed with the executable bit (`git update-index --chmod=+x`).
- Headers stay: short documentation still has sections.
- Documentation is as short as possible.

## Hard rules

- **A third-party container image is never run on this workstation.**
  No `docker run` and no `docker pull` of an image not published by Docker or by GitHub, scanners, linters and helper images included.
  A tool is installed as a local binary, and a tool with no local install path is left unwired and reported, never run from an image as a workaround.
  The images the repository already names, in `.istarci.yml`, a compose file or a task, were chosen by the owner and are the only exception.
- **Only GitHub Actions published by `github` or `docker` are used in workflows.**
  The reusable workflows and actions of `devpro/github-workflow-parts` are also allowed.
- **A tool is downloaded from its official release, and its SHA256 checksum is verified.**
  This holds for a workflow, a pipeline, a script and a Dockerfile, for every tool that no package manager of the runner or the image provides.
  An action outside the catalog becomes such an explicit download.
- **The tooling is bash and Node.js only.**
  A helper or a script is never written in Python.

## Writing style

Applies to Markdown, code comments, commit messages, command output, input descriptions, error messages and prose in scripts.

- **Natural, simple English, in the style of ASD-STE100.**
  Short sentences in the active voice, with common words.
- **A comment says why, not what, and the why is timeless.**
  The code says what it does.
  A comment records only what cannot be read off it: the failure it prevents, the constraint that made the obvious shape wrong,
  the alternative rejected and why.
  Never "used to", never "this replaced": a comment is not a conversation log.
- **A code comment starts with a verb and lower case, without a full stop when it is a single sentence.**
  "sets X for Y", "uses X, because Y", "does X, so that Y".
  Not "Read by X as Y, the Z being W".
- **One thought per line.**
  Every sentence starts on its own line, and a long one breaks at a clause boundary (after a comma, before "and" or "so"), never mid-clause.
  Lines follow `.editorconfig`: at most 180 characters, and 240 in Markdown.
- **No em dash, no en dash, nor a spaced hyphen standing in for one.**
  A colon, a comma, or a full stop.
- **No second person.**
  "The working tree", not "your working tree"; `<token>`, not `<your-token>`.
- Conventions are the repository's: a report states what the repository does, not what the reader asked for.
- `ini` is the fence language for `.properties` blocks, and `>` marks UI navigation, for example **Settings > General**.

## Repository conventions

- `ModelViewer` uses no content pipeline: a model is read from its file, so that any file can be opened.
- Assimp types stay in `Loading`. The rest of the code only knows `ModelScene`.
- What differs from one format to another is handled in `ModelImporter`, with a comment that gives the reason and a test when it can be reproduced.
- A file is never trusted: a bad one gives a message on the screen, and an absolute path in it is never followed.
- What a file asks for and the viewer does not show is a warning on the screen, never silent.
- A change to `Material.fx` is committed with `Material.mgfxo`, compiled again as `CONTRIBUTING.md` tells.
  It is checked on the `glTF samples` made for it: `NormalTangentTest`, `MetalRoughSpheres` and `AlphaBlendModeTest`.
- A new key gets a `KeyHint` in `ViewerGame.GetHints`, shown only when it acts on the current model.
- The models that open by default are in `src/ModelViewer/Models`, with their images.
- A pack of `download_library.mjs` is pinned to a commit of the repository of its author, and its license allows the download.
  Its models are never committed.
  A copy is allowed when the license allows it, and the author has no repository for these models.
- A package version is set in `Directory.Packages.props` only, never in a project file.

## Commands

```bash
dotnet build
dotnet test
dotnet run --project src/ModelViewer -- <file or folder>
```

A change to the drawing is checked on a screenshot, which the viewer takes by itself before it exits:

```bash
dotnet run --project src/ModelViewer -- <file> --press B,W --frames 60 --screenshot <file>.png
```

## Continuous integration

IstarCI runs the GitHub workflows locally on every commit, so CI is checked without a push.

- `istarci wait` waits for the run of `HEAD` and exits with its result, printing the log of each failed job.
- `istarci status` shows the last run, `istarci logs` its logs and `istarci posture` the security findings.

IstarCI is installed in WSL only.
From Windows, in PowerShell or Git Bash, the same commands run from the root of the repository through `wsl`:

```bash
wsl -- bash -lic "istarci wait"
```
