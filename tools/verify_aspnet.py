"""Exercise a freshly restored ASP.NET package in two independent Kestrel applications."""

import argparse
import concurrent.futures
import contextlib
import hashlib
import http.client
import io
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import tempfile
import time
import xml.etree.ElementTree as ET
from xml.sax.saxutils import quoteattr
import zipfile

from pypdf import PdfReader
import pypdfium2 as pdfium

ROOT = Path(__file__).resolve().parents[1]
SAMPLE = ROOT / "samples/RazorInvoice"
FIXTURE = ROOT / "tests/RazorConsumer"
FONTS = ROOT / "samples/FullBleed.DotNet.Showcase/Assets/fonts"
ID = "FullBleed.AspNetCore"
VERSION = (
    ET.parse(SAMPLE / "RazorInvoice.csproj").find(f".//PackageReference[@Include='{ID}']").get("Version")
)
PACKAGE = f"{ID}.{VERSION}.nupkg"
DISTRIBUTION = "razor-invoice.zip"


def require(condition, detail):
    if not condition:
        raise RuntimeError(str(detail))


def digest(data):
    return hashlib.sha256(data).hexdigest()


def bundle(target):
    sources = [
        "Program.cs",
        "PackingSlip.razor",
        "Views/Orders/Invoice.cshtml",
        "print.css",
        "kiln.svg",
        "RazorInvoice.csproj",
        "global.json",
        "README.md",
    ]
    files = {name: SAMPLE / name for name in sources}
    files["LICENSE"] = ROOT / "LICENSE"
    for filename in (
        "BebasNeue-Regular.ttf",
        "DMSerifDisplay-Regular.ttf",
        "DMSerifDisplay-Italic.ttf",
        "Inter-Variable.ttf",
        "BebasNeue-OFL.txt",
        "DMSerifDisplay-OFL.txt",
        "Inter-OFL.txt",
    ):
        files["Fonts/" + filename] = FONTS / filename
    with zipfile.ZipFile(target, "w") as archive:
        for name, path in sorted(files.items()):
            data = path.read_bytes()
            if path.suffix != ".ttf":
                data = data.replace(b"\r\n", b"\n")
            archive.writestr(zipfile.ZipInfo("RazorInvoice/" + name), data, zipfile.ZIP_DEFLATED)


def publish(directory, cache, feed):
    env = dict(
        os.environ,
        NUGET_PACKAGES=str(cache),
        DOTNET_CLI_TELEMETRY_OPTOUT="1",
        DOTNET_NOLOGO="1",
        DOTNET_CLI_UI_LANGUAGE="en",
        DOTNET_GENERATE_ASPNET_CERTIFICATE="false",
    )
    config = directory.parent / "consumer.config"
    extra = mapping = ""
    if feed:
        extra = f'<add key="candidate" value={quoteattr(str(feed))} />'
        mapping = f"""<packageSourceMapping>
          <packageSource key="candidate"><package pattern="{ID}" /></packageSource>
          <packageSource key="public"><package pattern="*" /></packageSource>
        </packageSourceMapping>"""
    config.write_text(
        f"""<configuration><packageSources>
        <clear/>{extra}<add key="public" value="https://api.nuget.org/v3/index.json" />
        </packageSources>{mapping}</configuration>""",
        encoding="utf-8",
    )
    output = directory.parent / (directory.name + "-published")
    for cmd in (
        ["restore", "--configfile", str(config), "--no-http-cache"],
        ["publish", "-c", "Release", "--no-restore", "--disable-build-servers", "-o", str(output)],
    ):
        subprocess.run(["dotnet", *cmd], cwd=directory, env=env, check=True, timeout=360)
    path = cache / ID.lower() / VERSION / PACKAGE.lower()
    if feed:
        require(path.read_bytes() == (feed / PACKAGE).read_bytes(), "Restored package differs from candidate")
    tree = ET.parse(cache / ID.lower() / VERSION / (ID.lower() + ".nuspec"))
    commit = tree.find(".//{*}repository").get("commit")
    require(
        commit and (not feed or commit == os.environ.get("GITHUB_SHA", commit)),
        "Package was built from a different commit",
    )
    return output / (directory.name + ".dll")


@contextlib.contextmanager
def serve(dll, *args):
    # Run outside the project and output directories. Port zero lets Kestrel choose a free port.
    log = dll.parent.parent / (dll.stem + ".log")
    env = dict(
        os.environ,
        DOTNET_ENVIRONMENT="Production",
        ASPNETCORE_ENVIRONMENT="Production",
        Logging__LogLevel__Default="Information",
        Logging__Console__FormatterOptions__ColorBehavior="Disabled",
    )
    with log.open("wb") as stream:
        process = subprocess.Popen(
            ["dotnet", str(dll), "--urls", "http://127.0.0.1:0", *args],
            cwd=dll.parent.parent,
            env=env,
            stdout=stream,
            stderr=stream,
        )
        try:
            for _ in range(400):
                content = log.read_text("utf-8", errors="replace")
                match = re.search(r"Now listening on: http://127\.0\.0\.1:(\d+)", content)
                require(process.poll() is None, content[-1400:])
                if match:
                    yield int(match.group(1))
                    return
                time.sleep(0.1)
            raise TimeoutError(content[-1000:])
        finally:
            if process.poll() is None:
                process.terminate()
            process.wait(timeout=20)


def get(port, path, status=200, method="GET"):
    request = http.client.HTTPConnection("127.0.0.1", port, timeout=50)
    try:
        request.request(method, "/" + path)
        response = request.getresponse()
        body = response.read()
        require(response.status == status, (path, response.status, body[:120]))
        return response.headers, body
    finally:
        request.close()


def pdf(port, path, strings, size, filename=None):
    headers, data = get(port, path)
    require(headers["Content-Type"] == "application/pdf", path)
    require(headers["Cache-Control"] == "private, no-store", path)
    require(headers["X-Content-Type-Options"] == "nosniff", path)
    require(int(headers["Content-Length"]) == len(data), path)
    disposition = headers.get("Content-Disposition")
    if filename:
        require(
            disposition and disposition.startswith("attachment;") and filename in disposition, disposition
        )
    else:
        require(not disposition, disposition)
    doc = PdfReader(io.BytesIO(data), strict=True)
    require(len(doc.pages) == 1, (path, len(doc.pages)))
    page = doc.pages[0]
    text = " ".join(page.extract_text().split())
    require(all(value in text for value in strings), (path, text))
    require(
        abs(float(page.mediabox.width) - size[0]) < 0.1 and abs(float(page.mediabox.height) - size[1]) < 0.1,
        page.mediabox,
    )
    return data, text


def problem(port, path, status):
    headers, body = get(port, path, status)
    require(headers["Content-Type"].startswith("application/problem+json"), path)
    require(json.loads(body)["status"] == status, path)
    require(b"private-" not in body and b"unsupported" not in body and b"%PDF" not in body, path)
    require(not headers.get("Content-Disposition"), path)
    if status == 503:
        require(headers["Retry-After"] == "2", path)


def verify_sample(server, out):
    checks = {}
    for invoice in (True, False):
        name = "invoice" if invoice else "packing-slip"
        path = name + ".pdf"
        strings = ["Tide Kiln", "TK-2048", "Lucía & Co.", "Breakfast bowl", "Serving plate", "Creamer"]
        strings += (
            ["Invoice", "15 Jun 2027", "Amount due USD 790.00", "256.00"]
            if invoice
            else ["Packing slip", "BK-08", "Total pieces 25", "Studio check"]
        )
        data, text = pdf(server, path, strings, (595.28, 841.89), "invoice-TK-2048.pdf" if invoice else None)
        require(
            invoice or not any(x in text for x in ("USD", "790.00", "32.00", "256.00")), "Slip exposed prices"
        )
        require(get(server, path)[1] == data, "Repeated output changed")
        (out / path).write_bytes(data)
        with pdfium.PdfDocument(data) as doc:
            image = doc[0].render(scale=2).to_pil().convert("RGB")
            # The studio mark includes a golden sun. The text and table use different colors.
            mark = image.crop((int(image.width * 0.60), 0, image.width, 220))
            colors = dict((rgb, count) for count, rgb in mark.getcolors(mark.width * mark.height))
            require(colors.get((245, 204, 130), 0) > 120, "Registered studio SVG missing")
            image.save(out / (name + ".png"))
            checks[name] = dict(pdf=digest(data), pixels=digest(image.tobytes()), bytes=len(data))
    get(server, "invoice.pdf", 405, "POST")
    get(server, "unknown.pdf", 404)
    return checks


def verify_checkout(root, expected):
    """Build the clone without the candidate feed or a cached adapter."""
    output = root / "from-checkout"
    cache = root / "checkout-packages"
    subprocess.run(
        [
            "dotnet", "publish", "-c", "Release", "--disable-build-servers",
            "--source", "https://api.nuget.org/v3/index.json",
            "--artifacts-path", str(root / "checkout-artifacts"), "-o", str(output),
        ],
        cwd=SAMPLE,
        env=dict(os.environ, NUGET_PACKAGES=str(cache)),
        check=True,
        timeout=360,
    )
    require(not (cache / ID.lower()).exists(), "Checkout fetched the adapter from a registry")
    with serve(output / "RazorInvoice.dll") as port:
        for name, record in expected.items():
            data = get(port, name + ".pdf")[1]
            require(digest(data) == record["pdf"], f"Checkout and package differ for {name}")


def verify_consumer(dll):
    def component(port):
        return pdf(
            port,
            "component",
            ["completed <b>text</b> & A", "scope-visible"],
            (432, 288),
            "r%C3%A9sum%C3%A9.pdf",
        )[0]

    with serve(dll) as port:
        original = component(port)
        pdf(port, "view", ["Paper layout", "view-data", "temporary", "Partial <i>model</i> & B"], (360, 360))
        pdf(port, "mvc-component", ["completed default", "fresh-scope"], (595.28, 841.89))
        for failure in ("throw", "bad-view", "missing"):
            problem(port, failure, 500)
            require(original == component(port), "Did not recover from " + failure)
        get(port, "cancel", 204)
        require(original == component(port), "Render slot lost after cancellation")
        with concurrent.futures.ThreadPoolExecutor(1) as pool:
            held = pool.submit(get, port, "hold")
            get(port, "entered")
            try:
                problem(port, "view", 503)
                problem(port, "component", 503)
            finally:
                get(port, "release")
            require(held.result()[1].startswith(b"%PDF"), "Held document failed")
        require(original == component(port), "Did not recover from saturation")
    log = (dll.parent.parent / (dll.stem + ".log")).read_text("utf8", errors="replace")
    require("private-order-marker" not in log, "Private exception leaked into logs")
    require(
        "PDF generation failed during font coverage" in log,
        "Missing glyph control failed for a different reason",
    )
    with serve(dll, "--components-only", "yes") as port:
        require(original == component(port), "A Minimal API should not require MVC")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--feed", type=Path, help="Directory containing the built package. Defaults to NuGet.org."
    )
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--sample", type=Path, help="Use a supplied sample ZIP instead of assembling it.")
    args = parser.parse_args()
    feed = args.feed.resolve() if args.feed else None
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=True)
    artifact = out / DISTRIBUTION
    if args.sample:
        shutil.copyfile(args.sample, artifact)
    else:
        bundle(artifact)
    with tempfile.TemporaryDirectory(prefix="razor-test-") as tmp:
        root = Path(tmp)
        cache = root / "packages"
        with zipfile.ZipFile(artifact) as archive:
            for entry in archive.namelist():
                require((root / entry).resolve().is_relative_to((root / "RazorInvoice").resolve()), entry)
            archive.extractall(root)
        consumer = root / "RazorConsumer"
        shutil.copytree(FIXTURE, consumer, ignore=shutil.ignore_patterns("bin", "obj"))
        sample_dll = publish(root / "RazorInvoice", cache, feed)
        with serve(sample_dll) as port:
            results = verify_sample(port, out)
        if not args.sample:
            verify_checkout(root, results)
        dll = publish(consumer, cache, feed)
        shutil.copyfile(FONTS / "Inter-Variable.ttf", dll.parent / "Inter-Variable.ttf")
        verify_consumer(dll)
        info = dict(
            package=PACKAGE,
            sha256=digest((cache / ID.lower() / VERSION / PACKAGE.lower()).read_bytes()),
            sample=digest(artifact.read_bytes()),
            platform=platform.system(),
            architecture=platform.machine(),
            source="candidate" if feed else "nuget.org",
            documents=results,
            checks=[
                "invoice",
                "packing-slip",
                *([] if args.sample else ["checkout-matches-package"]),
                "view-layout-partial",
                "async-component",
                "request-scope",
                "minimal-api",
                "escaping",
                "errors",
                "missing-glyph",
                "cancellation",
                "busy",
                "recovery",
            ],
        )
        (out / "verification.json").write_text(json.dumps(info, indent=2) + "\n", encoding="utf8")
        print(json.dumps(info))


if __name__ == "__main__":
    main()
