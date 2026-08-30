<p align="center">
  <img src="assets/logo.svg" width="112" alt="CHC Review Studio logo">
</p>

<h1 align="center">CHC Review Studio</h1>

<p align="center">
  A local-first Windows workbench for evidence-led CHC editorial review.
</p>

CHC Review Studio keeps the source document, rubric evidence, reviewer findings, canon decisions, and final tier in one focused desktop workspace. It helps reviewers diagnose writing and give precise Google Docs guidance without rewriting the submission for its author.

## Highlights

- Integrated read-only DOCX and text viewer with outline and search
- Weighted Entry, Story, and Group of Interest rubrics
- Visible 0–4 rating controls and keyboard-first criterion traversal
- Source-anchored evidence and reviewer findings
- Structured canon classifications, references, severity, resolution, and tier effects
- S–F scoring with evidence safeguards and cap precedence
- Atomic saves, rotating backups, per-review recovery, and source-change detection
- Editorial HTML reports and detailed CSV comment logs
- Fully local operation with no network dependency or telemetry

## Review workflow

1. Create a review and connect a source document.
2. Read, search, and select the source in **Document**.
3. Rate criteria and attach evidence in **Rubric**.
4. Record exact selections, directions, corrections, and canon issues in **Findings**.
5. Resolve caps, finish the teaching summary, and export from **Decision**.

The connected source is never edited. The reviewer records the smallest exact selection and explains what is wrong or what the author should do. Replacement wording is reserved for genuinely mechanical corrections.

## Scoring

Every rubric totals 100 weighted points. A final tier appears only after all criteria are rated.

| Tier | Score | Review outcome |
| --- | ---: | --- |
| S | 95–100 | Ready after final human proofreading |
| A | 88–94 | Minor revision |
| B | 78–87 | Targeted revision |
| C | 68–77 | Substantial revision |
| D | 55–67 | Major revision |
| E | 40–54 | Concept rework |
| F | 0–39 | Fundamentally unsuitable in its current form |

Safeguards prevent strong averages from hiding a critically weak category. Explicit canon, Minecraft-era, duplication, evidence, power, and eligibility checks can cap the final tier.

## Build

Requirements:

- Windows 10 or later
- .NET Framework 4 runtime and build tools supplied with Windows
- PowerShell

Run:

```powershell
.\build.ps1
```

The script builds the WPF application, generates the application icon, runs the automated checks, and places the executable in `dist`.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl+S | Save |
| Ctrl+Shift+S | Save As |
| Ctrl+O | Open review |
| Ctrl+F | Search source |
| Ctrl+Shift+F | Search the review |
| Alt+1–4 | Document, Rubric, Findings, Decision |
| J / K | Next / previous criterion |
| 0–4 | Rate the active criterion |
| E | Focus evidence |
| C | Create a finding from the source selection |
| Ctrl+Z | Undo finding deletion outside text editing |
| F6 | Cycle review panes |

## Review files and privacy

Reviews use the portable `.chcreview` JSON format. Recovery copies are stored under `%LocalAppData%\CHC Review Studio`. The application does not use network APIs, collect analytics, or modify connected source documents. See [PRIVACY.md](PRIVACY.md) for details.

## Project status

Version 2 is a functional desktop rebuild. The scoring and compatibility layer retain the original review format while the interface uses WPF, reusable styles, responsive grids, virtualized lists, and task-oriented navigation.
