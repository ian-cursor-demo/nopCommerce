# .NET migration review rules

Root project rules for pull requests that migrate this .NET solution or fix compile errors from that migration. Apply each rule only when its condition matches the diff.

## Target framework change without storefront evidence

If the diff changes `TargetFramework`, `TargetFrameworks`, or a `net` target moniker in a project file, `Directory.Build.props`, or `Directory.Build.targets`, and the pull request description does not include verify-nopcommerce evidence (screenshots or journey results), then:

- Add a blocking Bug titled "Target-framework change without verify-nopcommerce evidence"
- Body: "This pull request changes a target framework and the description has no verify-nopcommerce evidence. Add screenshots or journey results."

## Sync-over-async introduced while fixing compile errors

If a changed C# file adds `.Result`, `.Wait()`, or `GetAwaiter().GetResult()` on a task or value task, including when the surrounding edit is a compile-error fix, then:

- Add a blocking Bug titled "Sync-over-async introduced"
- Body: "Do not block on async work with .Result, .Wait(), or GetAwaiter().GetResult() to clear a compile error. Await the call, or keep the caller async."
- Flag only calls this diff introduces. Do not flag logical negation or an unrelated `Wait` method that does not block on a task.

## Warning suppression added only to silence migration warnings

If the diff adds a `#pragma warning disable`, or adds a null-forgiving `!` whose only role is to silence a nullable or migration warning, then:

- Add a blocking Bug titled "Migration warning silenced"
- Body: "A new #pragma warning disable, or a null-forgiving ! added only to silence a migration warning, hides the break. Fix the nullable or API change."
- Do not flag `!=`, a `!` used as logical negation, or a null-forgiving operator that records a real non-null invariant the diff already explains.

## Package bumped in one project only

If the diff raises a NuGet package version in one project, and the same package is not raised to that version in every other project that references it, or in the central package file when the solution has one (`Directory.Packages.props` or `PackageVersion` items), then:

- Add a blocking Bug titled "Package bump is not solution-wide"
- Body: "This package version changed in one project and not across the solution or the central package file. Update every reference together, or explain why this project must diverge."

## Swallowed exceptions

If a changed `catch` block swallows the exception (an empty body, or a body that does not rethrow, log, or otherwise surface the failure), then:

- Add a blocking Bug titled "Exception swallowed"
- Body: "This catch block discards the exception. Log it, return a failure, or rethrow. Do not swallow it to keep a migration compiling."

## Edits outside the files the task names

If the diff edits a file the task does not name (the issue, the pull request description, or the stated file list), and that file is not a project, props, or lock file required by a named change, then:

- Add a blocking Bug titled "Edit outside the files the task names"
- Body: "This diff changes a file the task does not name. Keep the change to the named files, or name the extra file in the task."

## Paths that require a human

If the diff changes any file under `src/Plugins/Nop.Plugin.Payments.*` or `src/Libraries/Nop.Services/Customers/`, then:

- Add a non-blocking Bug titled "human review required"
- Body: "human review required"
