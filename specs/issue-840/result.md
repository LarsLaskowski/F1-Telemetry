**Tier: `docs`.** The only change is to the *Skeleton* section of `/home/user/F1-Telemetry/.squad/stack.md`. `.squad/routing.md` (*Tiers*) counts that file as documentation. The edit touches neither *Security areas* nor a command the pipeline runs.

**Security areas touched:** none.

## Verified facts
- **S3453 is missing.** The *Skeleton* list in `.squad/stack.md` names S1144, S1172, S4487, S2325, CA1822, CS0067, S3264, CS0649 and RH2003, and the text allows "no other id". A search of `.squad`, `docs`, the Markdown files and `.editorconfig` finds no S3453 outside the work folder.
- **The diagnostic appears as the issue says.** I checked this with a scratch build using SonarAnalyzer.CSharp 10.37.0.15768, the version pinned in `Directory.Packages.props`. The probe set S3453 to `warning` explicitly.
  - A class with a private constructor whose only factory throws `NotImplementedException` raises S3453 on the class declaration and S1144 on the constructor. S1144 is already listed.
  - The same class with a factory that calls the constructor raises neither, so the pragma can go in mode `implement`.
  - A pragma around only the class declaration line suppresses S3453.
- **The class from the issue fits.** `AllowedHostSettings` (PR #839) is a sealed class with a private constructor. I did not look up the original diagnostic output of run #824.
- **No other place needs the change.** The list of allowed ids exists only in `.squad/stack.md`; no other file under `.squad`, `.claude`, `docs` or `.github`, nor `AGENTS.md` or `CLAUDE.md`, repeats it.

## Exact edit (owner: orchestrator)
File `.squad/stack.md`, section *Skeleton*. The location is stated because the following sentence speaks of wrapping "members", while S3453 is reported on the class.

Old text:
```
CS0067 and S3264 (an event never raised yet), CS0649 (a field never assigned yet) and RH2003
(`NotImplementedException`). Wrap exactly the members that raise one in `#pragma warning disable <the ids the
```
New text:
```
CS0067 and S3264 (an event never raised yet), CS0649 (a field never assigned yet), S3453 (a class with a private
constructor whose factory is still a skeleton, reported on the class declaration line) and RH2003
(`NotImplementedException`). Wrap exactly the members that raise one in `#pragma warning disable <the ids the
```

## Acceptance criteria
- **AC1:** The allowed ids under *Skeleton* in `.squad/stack.md` include S3453, described as a class with a private constructor whose factory is still a skeleton, reported on the class declaration line. Check: the Reviewer reads the diff.
- **AC2:** All ids listed before, the "no other id" rule and the duty to remove the pragmas in mode `implement` are unchanged. Check: the Reviewer reads the diff.
- **AC3:** Outside `specs/`, the diff changes only `.squad/stack.md`. Check: `scope-check.py --tier docs`.

## Other points
- **Options considered:** one option, extending the existing list. The analyzer raises the id by construction, like the ids already there.
- **Decision record:** none, as this extends an existing list.
- **Changelog, area documents, `docs/ARCHITECTURE.md`:** no update, as there is no product behavior change.
- **Template:** the same gap in `profiles/dotnet/seed/.squad/stack.md` is outside this PR. The `squad-upstream` issue at step 12 can use the same new text and the probe result above.

RESULT: DONE
