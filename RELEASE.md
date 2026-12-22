# Release process

Every release of Khai Long Note Sync is scanned on
[VirusTotal](https://www.virustotal.com/gui/home/upload) before it is
announced, and the results are published with the release. This page is the
checklist, and the honest limits of what the scan proves.

## Checklist

1. Build in CI and download the exact artifacts that will be published:
   the x64 zip and the x86 zip. Scan the files people will actually
   download, not a local rebuild that merely came from the same source.
2. Compute the SHA-256 of each zip and keep it with the release notes:

   ```powershell
   Get-FileHash .\KhaiLongNoteSync-spike-x64.zip -Algorithm SHA256
   Get-FileHash .\KhaiLongNoteSync-spike-x86.zip -Algorithm SHA256
   ```

3. Upload each zip to VirusTotal (drag it onto the upload page, or use the
   file picker). No account is needed to upload and read a result.
4. Publish, in the release notes, for each architecture: the file name, its
   SHA-256, and the link to its VirusTotal result. The hash is what ties
   the scan to the file: a reader can hash their download and check it is
   the same bytes that were scanned.
5. If a file changes by even one byte — a rebuild, a re-zip, a renamed
   entry — the old scan no longer describes it. Recompute the hash and
   scan again before publishing.

## What the scan does and does not prove

A clean VirusTotal result means many antivirus engines, on that day, did
not detect anything in that exact file. That is real evidence, and it is
not a certificate: it cannot prove a file is safe, only that no engine
recognised it as harmful. The source is public and the build runs in
public CI for the same reason — the scan is one check among several, not
a substitute for being able to read the code.

The DLL is not code-signed yet. Unsigned binaries, especially ones that
talk to the network and store a token, are exactly what heuristic engines
flag by mistake, and Windows SmartScreen may warn about an unknown
publisher. If some engines flag a release, the result is published as it
stands, with an explanation of what was flagged and why it is believed to
be a false positive. Hiding a flagged result would make the clean ones
worthless.

## For people downloading

Before installing, check the SHA-256 of your download against the release
notes, and open the VirusTotal link to see the scan of that exact file.
If the hash differs, do not install it: you have different bytes from the
ones that were scanned, whatever the file name says.
