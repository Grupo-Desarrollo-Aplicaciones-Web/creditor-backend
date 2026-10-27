# Contribution workflow

Use GitFlow and English Conventional Commits.

| Branch | Base | Purpose |
| --- | --- | --- |
| `main` | Repository initialization | Reviewed releases. |
| `develop` | `main` | Integration of the next increment. |
| `feature/<topic>` | `develop` | One coherent capability, integrated with `git merge --no-ff`. |
| `release/<version>` | `develop` | Approved release preparation; merge to main and back to develop. |
| `hotfix/<topic>` | `main` | Corrections to an existing release. |

Make logical commits with explicit file paths. Run the checks for the change before integrating a feature. Preserve feature branches for local review. Do not rewrite authorship, discard unrelated changes or publish without authorization. The current work is local: no push, remote repository, final release or deployment is authorized.

Miguel's commits use `MIguelAngelES7 <95198651+MiguelAngel0107@users.noreply.github.com>`. Record other collaborators only for work they actually performed.
