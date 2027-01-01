# Development and release workflow

## Repository layout

```text
native/fullbleed-dotnet-native/  Rust cdylib bridge
src/FullBleed.DotNet/           managed library and CLI client
tests/FullBleed.DotNet.Tests/   unit and real-engine integration tests
samples/                        executable examples
runtimes/{rid}/native/          generated/staged package assets
scripts/                        build, verify, and pack entrypoints
```

The native crate pins the published Fullbleed `2.5.51` crate with an exact Cargo dependency and a checked-in lockfile. The build and tests need no sibling engine checkout. Build scripts require the requested RID to match the Rust host, so an x64 binary cannot silently be staged as ARM64.

## Local verification

```powershell
./scripts/verify.ps1
```

This stages the host native library, checks Rust formatting and Clippy, runs native tests, verifies managed formatting, builds the full solution, and runs the managed test suite. The integration suite verifies deterministic rendering, diagnostics, metrics, PNG output, in-memory and direct-to-file batches, fixed and reflow compiled bindings, inspection, template stamping/composition, concurrency, and failure-path recovery.

CLI integration tests run when the independently installed `fullbleed` command is available. A render failure is a test failure. CI installs `fullbleed==2.5.51` and sets `FULLBLEED_REQUIRE_CLI=1`, making a missing CLI a failure too. Native integration tests are unconditional once the bridge is built. The registered-font fixture includes its font and OFL notice.

## Local package

```powershell
./scripts/pack.ps1
```

The resulting package contains only the current host RID unless other native assets were already staged. Do not describe a package as multi-platform unless its `.nupkg` has been inspected for every claimed `runtimes/{rid}/native/` entry.

Exercise the packed package through a clean `PackageReference` consumer:

```powershell
./scripts/package-smoke.ps1 -SkipPack
./scripts/package-smoke.ps1 -SkipPack -TargetFramework net10.0 -OutputDirectory artifacts/package-smoke-net10
```

Install the matching stable SDK for each requested framework. The consumer pins that SDK family in its own `global.json`, disallows major runtime roll-forward, and fails if its actual runtime differs from the requested .NET version. The default remains `net8.0`; `net9.0` and `net10.0` are also accepted.

## CI package assembly

The CI matrix compiles native assets on matching Windows, Linux, Intel macOS, and Apple Silicon macOS runners. A packaging job downloads each artifact into its RID directory and packs once. `tools/verify_package.py --all-rids` checks native binary architectures, managed dependency metadata, required notices, and staged-versus-packaged hashes.

A second matrix consumes that same assembled package on .NET 8, 9, and 10 for each of the four platforms (12 consumers). `scripts/package-smoke.ps1` creates a consumer and a fresh NuGet cache outside the checkout and clears `FULLBLEED_NATIVE_LIBRARY` for the child run. This prevents the development resolver from masking missing or incorrect packaged assets. Its retained PDF, PNG, compiled-record PDF, and JSON hashes come from the package, not a ProjectReference. Evidence includes the SDK, target framework, actual runtime version, and package checksum.

The evidence job independently checks six fixtures: the styled invoice, an explicit regular-face invoice control, weight-700 bold text, two fixed records, two reflow records, and Unicode text using a separately registered Noto Sans font. It compares their PDF bytes and saved-PDF PNG previews across all 12 consumers, plus the invoice's HTML preview. It also rejects evidence from a missing or incorrect framework/platform combination. `pypdf` and PDFium must agree on extracted text; FontTools checks embedded glyph programs, metrics, mappings, checksums, notices, and compact metadata against all five source fonts. These readers are release-check dependencies, not dependencies of applications using the .NET package.

Each isolated consumer also renders 22 regular/italic family cases: explicit-face controls, both registration orders through ordinary/fixed/reflow output, and ordinary `@font-face` mappings. The independent family verifier checks embedded face names and notice tables, extracted text, and native/PDFium preview pixels against those controls. Their PDFs and previews must agree across all 12 consumers.

### Generated-counter verification

Each isolated package consumer renders 70 counter documents through direct,
compiled, fixed-record, throughput reflow and compact reflow APIs: 350 saved
PDFs and 576 pages. The two batch records use distinct names. pypdf and PDFium
must agree on each page's raw text; the reader checks every record range,
counter sequence and binding, plus heading placement with glyph geometry.
The fixed-batch API paints bound text separately from static content, so raw
PDF stream order is retained without a logical reading-order claim.

```sh
python tools/verify_generated_counters.py artifacts/package-smoke/generated-counters
python tools/compare_generated_counter_control.py artifacts/package-smoke/generated-counters
```

All twelve consumers must produce identical saved PDFs, native witness previews
and extracted sequences. The retained public NuGet 0.2.9 control covers the
eleven new `display: contents` cases. Its seven failures must be corrected,
and its four healthy sequences and page counts must stay unchanged. The 59
prior inputs remain unchanged; CI requires all 70 candidate cases to pass. The focused
`generated-counter-evidence` artifact retains inputs, saved output and the
comparison. These fixtures do not establish complete CSS conformance or browser
raster parity. See the [core guide and remaining limitations](https://github.com/fullbleed-engine/fullbleed-official/blob/v2.5.51/docs/generated-content.md).

### Page-font verification

Each isolated package consumer renders eight page-font layouts through direct,
compiled, fixed-record, throughput reflow and compact reflow APIs. The 40 pairs
produce 144 pages per consumer. Inputs are retained from the verified 2.5.48
core/Node cases, using the same licensed Noto Sans and DM Serif Display fonts.
The weight descriptor uses distinct supplied faces as selection markers; it is
not a check of physical bold synthesis.

```sh
python tools/verify_page_margin_fonts.py artifacts/package-smoke/page-margin-fonts
python tools/compare_page_margin_font_control.py artifacts/package-smoke/page-margin-fonts
```

The verifier checks exact text, embedded footer faces and sizes, page counts,
repeat rendering, native previews and independent PDFium pixels. The same
assembled package must produce identical output across all twelve consumers.
The retained public NuGet 0.2.7 output supplies eight failing alias cases and an
incorrect explicit fallback-family control. Pair equality alone cannot detect
that control's wrong font, so the candidate must also pass independent face
inspection. Seven healthy old controls retain their PDF bytes, text and pixels.
CI retains the focused `page-margin-font-evidence` artifact with the package
identity, cross-platform summary, candidate output and old-package comparison.
These checks do not establish general CSS parity or standards conformance.

## Document regression verification

Each isolated package consumer previews 39 retained PDFs with 43 pages. These
cover independently embedded Inter/Noto Sans subsets, regular and bold text,
both subset orders, merged pages, and a three-record certificate. The compact
fixture archive includes its source provenance and font licenses. Source PDF
bytes stay unchanged, repeated previews must match, and twelve pairs compare
composed/merged pages with equivalent controls.

The consumer also renders 41 retained generated-quotation inputs through direct,
compiled, and two-record reflow APIs: 123 documents and 164 pages. The records
exercise quotation depth reset as well as normal and silent quotation tokens.
Independent pypdf and PDFium readers check exact text and page counts. Native
previews and PDFs are compared across all twelve platform/framework consumers.

```sh
python tools/verify_document_regressions.py artifacts/package-smoke/document-regressions
python tools/compare_document_packages.py artifacts/package-smoke
```

The public NuGet 0.2.2 package supplies the negative control. Its archive hash,
engine 2.5.37 provenance, incorrect previews, and quotation outputs are retained.
Healthy controls and earlier fixture families remain subject to byte comparisons.
These checks cover the listed cases; they do not establish general raster parity
or a standards-conformance claim.

## Table-wrapping verification

Each isolated package consumer renders 35 retained core fixtures through both
direct and compiled C# APIs. They cover Japanese text, long Latin tokens,
`word-break`, `overflow-wrap`, `line-break`, inline and block children, fixed
tables, and authored child widths/minimum widths. Intentional `nowrap`,
`keep-all`, and unbreakable-content controls must preserve their behavior.

```sh
python tools/verify_table_wrapping.py artifacts/package-smoke/table-wrapping
python tools/compare_table_wrapping_packages.py artifacts/package-smoke
```

The fixture JSON is retained byte for byte from the
[verified JavaScript integration](https://github.com/fullbleed-engine/fullbleed-node/blob/c5513fe4f7d0c82cfef084d76ff6df7ab3b0c710/test/fixtures/table-wrapping-2.5.37.json),
which records its original Python/core source and expected failure set. A
renamed, test-only BIZ UDPGothic subset includes its source metadata and OFL
notice; it is not a general-purpose Japanese font shipped to applications.

The independent verifier checks exact extracted content, character positions,
authored widths, one-page layout, and visible previews. The evidence job
compares the 70 PDFs and native previews across all twelve consumers, running
its independent PDFium inspections on the same evidence host. PDFium's own
rasterization and glyph bounds for the six unembedded-Helvetica fixtures can
differ between reader operating systems; this is separate from Fullbleed's
deterministic PDF and preview output.

The comparison installs the actual public NuGet 0.2.1 package, verifies its
archive hash and engine 2.5.35 provenance, and requires its known 18 failures
per rendering mode. All 17 healthy cases per mode must retain identical PDFs,
native previews, independent PDFium pixels, text, and glyph bounds on the same
host. Existing package fixture PDFs and native previews must also remain
byte-identical. CI retains the baseline, inputs, font, reports, and previews in
`table-wrapping-comparison`; these checks do not establish universal CSS parity.

## Engine regression verification

The package consumer renders thirteen retained counter, filtered-clipping,
border-image and floated-first-letter layouts through direct and compiled
output. It preserves HTML/CSS, repeat-render checks, saved-PDF previews and
HTML previews. `tools/verify_engine_regressions.py <consumer>/engine-regressions`
checks emitted counter labels, interior colors, and character/decoration bounds
against the independently reviewed Chrome print references. It uses the exact
Noto Sans font recorded in `Assets/engine-2.5.22.json`.

The fixture JSON and checker expectations originate in the
[verified JavaScript integration](https://github.com/fullbleed-engine/fullbleed-node/blob/1f6f00f7239e8378794b6aabaef6511a6504da8d/test/fixtures/engine-2.5.22.json).
The JSON is retained byte for byte, including its upstream source hashes and
reference provenance. These expectations are independent of the .NET candidate.

CI checks all 26 outputs across the twelve platform/framework consumers and
requires identical PDFs, native previews, independent PDFium pixels and text.
`tools/compare_engine_packages.py <consumer>` runs the same inputs through the
hash-pinned public 0.1.7 package. The previous package must fail at least one
case in each of the four fix families; every candidate case must pass. The two
healthy nested-counter controls retain identical PDFs, previews and text.
The `engine-regression-comparison` artifact retains those old PDFs and results.
These checks cover the recorded layouts and do not establish general CSS parity.

## Pagination verification

Each isolated consumer renders nine retained layouts through direct and compiled
output: six long-table overflow variants, auto-height and fixed-height forced
breaks, and footnotes on a line that moves to the next page. Inputs are copied
byte for byte from the [published 2.5.35 playground fixtures](https://github.com/fullbleed-engine/docs/blob/0ff865479d3084b5476973f5d7353ce48cbed4d6/tools/playground-fixtures/pagination.json),
including their Node source provenance.

`tools/verify_pagination_outputs.py <consumer>/pagination` checks page counts,
all 80 table rows exactly once, repeated headers, marker placement, footnotes
following their callouts, physical glyph bounds, independent text extraction,
and visible previews. CI compares all 18 PDFs and native/PDFium previews across
the twelve platform/framework consumers. Repeated renders must be identical.

`tools/compare_pagination_packages.py <consumer>` repeats the same inputs with
hash-pinned public 0.2.0. All eight defective layouts must fail in each mode;
every candidate output must pass. The fixed-height control must preserve its
PDF bytes, native previews, PDFium pixels and text. The `pagination-comparison`
artifact retains old PDFs, exact sources, previews, package identity and results.
The same comparison checks the existing PDF/native preview outputs against
0.2.0. Only the two tagged PDF byte sequences change: table borders now use
artifact marking outside cell MCIDs. `review_engine_upgrade.py` requires
identical drawing operators, text/glyph ownership and other PDF objects; all
legacy previews and ordinary PDFs remain byte-identical. The artifact retains
the old tagged PDFs and this review. Existing historical fixture hashes remain
unchanged; independent profile validation still runs separately.

## Tagged-structure verification

The isolated NuGet consumer also renders a rich specimen through ordinary PDF,
PDF/UA-1 and PDF/UA-2 profiles. It includes mixed-size decorated text, scoped
headers, nested lists, a definition list, and figures with first/last captions.
Every run retains exact source, PDF bytes, native previews and diagnostics.

`tools/verify_tagged_structure.py <consumer>/tagged-structure` verifies hashes,
text, structure-tree presence and the two PDF/UA profiles with veraPDF 1.30.2.
The maintainer-only validator download has a pinned SHA-256 and requires Java.
CI runs it on all 12 platform/framework consumers, then compares PDF bytes,
previews, text and validator results. None of these tools are runtime NuGet
dependencies.

`tools/compare_tagged_packages.py <consumer>` downloads hash-pinned public 0.1.6
and runs the same isolated consumer. Both old PDF/UA outputs must fail the
independent validator and the candidate must pass. The ordinary PDF bytes,
all text and previews must remain unchanged. The `tagged-structure-comparison`
artifact retains the failing old PDFs and validator reports. These are
specimen-level machine checks, not blanket PDF accessibility acceptance.

## Standard-font preview verification

After creating an isolated packed consumer, run:

```sh
python tools/verify_standard_fonts.py artifacts/package-smoke/standard-fonts
```

The fixture uses all twelve Latin standard faces without embedded font programs, plus an embedded Inter control, through ordinary PDF, fixed bindings, reflow and compact reflow output: 52 cases. It retains inputs, PDFs, repeated saved-PDF previews, direct HTML previews, text/font inspection and independent PDFium images. Every candidate preview must contain visible text; hashes must agree across all 12 platform/framework consumers.

CI also runs `tools/compare_standard_font_packages.py` inside a private Linux mount namespace. The script refuses to run outside that isolated namespace, hides the system-font directories with temporary bind mounts, and clears `FULLBLEED_FONT_DIR`. It runs the same isolated consumers from hash-pinned public 0.1.5 and the candidate NuGet. The old package must produce blank previews for all 48 unembedded-font cases and twelve direct HTML previews; the candidate must pass. All 52 PDF byte sequences and the four embedded-font controls must remain unchanged. Candidate preview hashes must match the ordinary host's output. Host fonts are never modified.

The `standard-font-comparison` artifact retains both consumers' outputs, package identity, logs and the comparison. These fixtures establish portable previews for the tested Latin faces; they do not establish original-font-design parity, universal glyph coverage or PDF conformance. The core's full Standard 14 glyph checks are separate. The historical reviewed 2.5.10 layout hashes remain unchanged.

## Inline-layout verification

Every isolated package consumer renders 54 cases: 12 wrapping styles through ordinary PDF, compiled fixed, throughput reflow, and compact reflow output, plus flex and inline-block labels at three letter spacings. The tests retain exact HTML/CSS, explicit font files and licenses, PDF bytes, and saved-PDF previews. Rendering twice must produce identical PDF bytes.

```sh
python tools/verify_inline_layout.py artifacts/package-smoke/inline-layout
python tools/compare_inline_packages.py artifacts/package-smoke
```

Use the independent reader dependencies listed below. The comparison requires the .NET 8 SDK and PowerShell (`pwsh`, or `--shell` with an explicit path). It checks the downloaded public 0.1.4 package's SHA-256 and engine provenance, then runs the same consumer outside the checkout. That package must fail the reviewed 40 styled-wrapping cases and four tracked-label cases. Ten healthy controls must keep the same text; eight wrapping controls also keep identical PDF bytes and native/PDFium previews. Corrected intrinsic advances move the two zero-tracking label controls slightly. Their output must match the separately reviewed PDF/preview hashes in `tests/FullBleed.DotNet.PackageSmoke/reviewed-layout-2.5.10.json`. Every candidate case must pass.

The verifier checks content with pypdf and PDFium, then checks physical word positions for overlap, line order, boundaries, and unintended wrapping. Fixed bindings paint replacements after the static base in the PDF stream; their content is checked once and their visual order is verified independently. Proportional Helvetica and Times spacing is compared with a whole-string control. Their native previews use the engine's bundled outline substitutes. Their visual check also uses PDFium independently.

CI checks all 12 platform/framework consumers. All 54 PDF byte sequences, independent PDFium pixel buffers and native PNG bytes must agree across consumers. The verifier confirms that 46 fixtures embed their fonts and that eight exercise unembedded Helvetica/Times faces. Per-platform hashes remain in the evidence for inspection.

`inline-comparison` retains the old outputs, failure report, package identity, and before/after summary; candidate output is retained in `package-consumer-*` and `cross-platform-evidence`. These are fixture-specific checks, not universal rendering parity or standards-conformance evidence.

## Font output comparison

After creating an isolated consumer with `scripts/package-smoke.ps1`, install the independent readers in a maintainer environment:

```sh
python -m pip install pypdf==6.19.0 pypdfium2==5.14.0 fonttools==4.65.0 pillow==12.3.0
python tools/verify_font_outputs.py artifacts/package-smoke
python tools/verify_font_families.py artifacts/package-smoke/font-families
python tools/compare_font_packages.py artifacts/package-smoke
```

The comparison script requires PowerShell (`pwsh`, or an explicit `--shell` path) and the .NET 8 SDK. It retains the public `0.1.3` package as the font-family negative control, checking its pinned SHA-256 and engine provenance before rendering the same inputs in another isolated consumer. That package must fail the normal-text family check when italic is registered first, while still passing the glyph/metric checks. The current invoice must match its explicit regular-face control. Fixed, reflow, and Unicode fixtures preserve PDF bytes, extracted text, native previews, and PDFium pixels across versions.

The invoice, its explicit-face control, and the bold fixture retain their normalized text but change layout in engine 2.5.10: inline advances use the corrected spacing and tracked footer labels use their corrected intrinsic widths. These three outputs must match the reviewed versioned PDF/preview hashes, in addition to the independent glyph, metric, face-selection, and text checks. The baseline is not regenerated by CI. These checks make no general parity or speed claim; the historical [0.1.4 release evidence](https://github.com/fullbleed-engine/fullbleed-dotnet/releases/tag/v0.1.4) retains the earlier comparison before the inline-layout change.

The earlier 0.1.2-to-0.1.3 compaction comparison remains available in the [0.1.3 release evidence](https://github.com/fullbleed-engine/fullbleed-dotnet/releases/tag/v0.1.3). Its historical inputs and measurements are not rewritten for the family-selection fix.

CI retains the baseline PDFs and previews, exact input HTML/CSS/records, source fonts with licenses, package checksums, reader versions, negative-control result, and comparison report in `font-comparison`. The candidate outputs are in the corresponding `package-consumer-*` artifacts; `cross-platform-evidence` retains the independent reports and PDFium renders for all 12 consumers. Locally the comparison writes to a new `artifacts/font-comparison` directory; pass `--output` to preserve an earlier run.

When changing the Cargo lockfile, use Python 3.11 or later to regenerate and inspect the committed dependency provenance and upstream license texts:

```sh
python tools/native_provenance.py
python tools/native_provenance.py --check
```

The package includes `native-provenance.json` and `licenses/native/`. Python is needed for these maintainer checks and the CLI integration lane; applications using the native .NET bindings do not need Python.

## Component authoring verification

The assembled-package consumer compiles the actual `InvoiceDocument.cs` sample
against the packaged managed assembly. Fourteen fixtures cover normal, paid,
empty, credit, escaped-data and four-page invoices; class and descendant rules;
inline-border overrides and controls that remove classes or inline styling;
compiled fixed/reflow templates; and ordered batching. The fixture inputs,
21 PDF pages and native previews are retained for every platform/framework.

```sh
python tools/verify_component_outputs.py artifacts/package-smoke/components
```

Using the independent readers listed above, this checks content with pypdf and
PDFium, page counts, every glyph's page bounds, PDF colors and font sizes,
visible native previews, expected invoice totals, and all 40 rows exactly once.
`verify_consumer_evidence.py` compares source hashes, PDFs, native previews,
independent PDFium pixels, text and glyph bounds across all twelve consumers.
Class-removal and inline-removal controls must change the expected rendered
styles. These checks concern the recorded fixtures, not full language parity.

Older-package comparisons deliberately omit the new component fixture source:
the 0.1.x managed assemblies do not export this API. All existing legacy
fixtures continue to run against those packages unchanged.

## Text-decoration verification

The isolated package consumer renders sixteen explicit-font inputs through
direct, compiled, fixed-record, reflow and compact modes: eighty PDFs and 128
pages. Cases cover continuous lines across word spaces, inherited decorations,
raised spans, collapsed edges, atomic-inline boundaries and decoration shadows.
The inputs retain the exact Inter font hash and per-mode expectations from the
published Fullbleed 2.5.40 core.

```sh
python tools/verify_text_decorations.py artifacts/package-smoke/text-decorations
python tools/compare_text_decoration_control.py artifacts/package-smoke/text-decorations
```

Independent PDF readers check text and every glyph position. PDFium renders and
144-DPI native previews must match the recorded pixels and decoration bounds.
Removing decorations must preserve glyph positions; collapsing equivalent
whitespace must preserve painted output. The assembled-package check also
compares the actual PDF and native PNG bytes across all twelve consumers.

The second command inspects sixteen retained Windows .NET 8 outputs from the
signature-verified public 0.2.3 package. It must reject thirteen known direct
failures and preserve the three healthy PDF and preview controls byte for byte.
The fixture archive includes its input strings, capture source, native-module
hash and public-package hash. CI inspects these saved controls without rerunning
the old engine or claiming a fresh registry download. These checks cover the
recorded cases; they do not establish arbitrary-document parity or conformance.

## NuGet trusted publishing

The `Release NuGet` workflow validates and consumes the package on all four platforms before publishing the exact validated artifact. It publishes only from a `v<package-version>` tag. Manual branch runs validate without uploading.

Configure a NuGet trusted-publishing policy for owner `fullbleed-engine`, repository `fullbleed-dotnet`, workflow `release.yml`, environment `nuget`, and package pattern `FullBleed.DotNet`. Set the account's public NuGet profile name as repository variable `NUGET_USER`. The publishing job exchanges GitHub OIDC for a temporary credential; no long-lived API key is needed.

After publication, verify NuGet's public index, package metadata, and downloaded contents. NuGet can add a repository signature, so compare archive entries and native-library hashes against the retained manifest rather than expecting the signed package's whole-file hash to equal the unsigned upload. Keep publication claims separate from a successful build.

## Release checklist

1. Synchronize managed bridge, native bridge, Fullbleed dependency, changelog, and package metadata deliberately.
2. Run the full native/managed matrix.
3. Inspect NuGet contents and dependency metadata.
4. Exercise the packed package in a clean consumer for each RID.
5. Retain deterministic hashes, PDF inspection output, and any profile/conformance evidence used in release claims.
6. Publish only after package ownership and ecosystem registration are independently confirmed.

## Adding native functionality

Prefer a narrow exported operation over exposing Rust layout directly. Keep input/output ownership explicit, initialize every out parameter before work, convert panics to status codes, and add a managed integration test that forces both success and error cleanup paths.

Thirteen explicit Base-14 font witnesses are rendered by each isolated package
consumer. Independent PDF inspection checks the selected text fonts and saved
previews across all twelve platform/runtime combinations. The retained public
0.2.10 control supplies eleven incorrect font selections and two healthy
controls; the candidate must correct the failures and preserve those controls.

## Razor results for ASP.NET Core

`src/FullBleed.AspNetCore` is a separate managed NuGet package. It consumes the published `FullBleed.DotNet` package pinned in `Directory.Packages.props`. It can be released without rebuilding the Rust bridge. Its sample and consumer tests stay outside the native solution because they restore the finished adapter.

With a .NET 10 SDK, Python 3.12 and the PDF readers in `.github/workflows/aspnet.yml`, run the following from the checkout in a POSIX shell. The pack command runs outside the repository so the .NET 8 SDK pin for the native solution stays in effect for its own builds.

```sh
repo="$PWD"
(cd "$(mktemp -d)" && dotnet pack "$repo/src/FullBleed.AspNetCore" -c Release -o "$repo/artifacts/aspnet-feed")
python tools/verify_aspnet.py --feed artifacts/aspnet-feed --output artifacts/aspnet-results
```

The verifier assembles the sample ZIP, extracts it away from the checkout, restores the candidate into a fresh package cache and runs the published app. It checks the HTTP responses, PDF text, dimensions, studio mark and repeated bytes. A second app covers MVC layout and partial resolution, asynchronous rendering, request scopes, escaping, cancellation, errors, saturation and recovery. Omit `--feed` to exercise the public package.

For a release, synchronize the adapter version in its project, sample, test consumer and package README. Use an `aspnet-vX.Y.Z` tag on the verified commit. The release workflow rebuilds the adapter and runs the consumer matrix before publishing the same package with the repository's NuGet trusted publisher. Native binding releases retain their existing `vX.Y.Z` tags.
