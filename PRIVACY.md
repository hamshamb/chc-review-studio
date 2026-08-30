# Privacy

CHC Review Studio is a local-first desktop application.

- It does not contain network, analytics, advertising, account, or telemetry features.
- It does not upload source documents, reviews, findings, or exports.
- Connected source documents are opened read-only and are never modified.
- Working reviews are stored only where the reviewer chooses.
- Per-review recovery copies and the recent-file list are stored under `%LocalAppData%\CHC Review Studio`.
- HTML and CSV reports are created only when the reviewer chooses an export destination.
- Clipboard access occurs only when the reviewer chooses **Copy summary**.
- External applications are opened only when the reviewer chooses **Open externally** or opens an exported report.

Removing the `%LocalAppData%\CHC Review Studio` folder deletes local recovery and recent-file data. Saved `.chcreview` files and exported reports remain in their chosen locations.
