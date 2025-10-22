# Repository Guidelines

## Project Structure & Module Organization
- Unity project. Core paths:
  - `Assets/PRT` — scripts (`Scripts/`), shaders & materials (`Shaders/`), editor tooling (`Editor/`), and precomputed data (`Outputs/`).
  - `Assets/Scenes` — sample scene(s) (e.g., `SampleScene.unity`).
  - `Assets/cubemap` — environment cubemaps and materials.
  - `Packages`, `ProjectSettings` — package and project configuration (do not edit manually unless you know why).
- Keep runtime code in `Assets/PRT/Scripts`, editor-only code in `Assets/PRT/Editor`, and rendering assets in `Assets/PRT/Shaders`.

## Build, Test, and Development Commands
- Unity version is recorded in `ProjectSettings/ProjectVersion.txt`. Open via Unity Hub using that editor version.
- Play locally: open `SampleScene.unity` and press Play.
- Batch builds (optional, if you add a build script):
  - Windows example: `"<UnityEditor>\\Unity.exe" -batchmode -quit -projectPath . -executeMethod BuildScript.BuildWindows`
- Run tests in Editor: Window > General > Test Runner (EditMode/PlayMode).
- Batch tests (CI): `Unity.exe -batchmode -quit -projectPath . -runTests -testResults results.xml`.

## Coding Style & Naming Conventions
- C# with 4-space indentation; UTF-8; end files with newline.
- Types/methods: PascalCase. Fields: camelCase; private fields prefixed `_` (e.g., `_sampleCount`).
- One public type per file; file name must match the type (Unity requirement).
- Place editor-only types under an `Editor/` folder; shaders use `.shader`, materials `.mat`.
- Keep `.meta` files committed; avoid changes in `ProjectSettings` unless required.

## Testing Guidelines
- Unity Test Framework (NUnit). Place tests under `Assets/Tests/` with `EditMode` and/or `PlayMode` subfolders.
- Name tests `ClassNameTests.cs`; use `[Test]` and `[UnityTest]` as appropriate.
- Aim for coverage on core PRT logic (`Assets/PRT/Scripts`).

## Commit & Pull Request Guidelines
- Use Conventional Commits (e.g., `feat:`, `fix:`, `docs:`) and present-tense subjects.
- PRs must include: clear description, linked issues, test results/screenshots when visual output changes, and notes on asset/shader impacts.
- Keep PRs focused; include updated `.meta` and remove unintended asset churn.

## Security & Configuration Tips
- Do not commit `Library/` or temporary exports. Prefer Git LFS for large binaries if enabled.
- In Editor: Version Control = Visible Meta Files; Asset Serialization = Force Text for stable diffs.
