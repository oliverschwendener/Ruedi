# Release to the Microsoft Store

Ruedi is reserved in Partner Center as `1915OliverSchwendener.Ruedi` (Store ID `9N69QPBR8ZKJ`).

1. Tag the commit to release and push the tag, e.g. `git tag v0.1.0` and `git push origin v0.1.0`. The tag becomes the
   package version `0.1.0.0`, which must be higher than the last submission's. Versions below 1.0 mark pre-releases.
2. On GitHub, open **Actions → Store package → Run workflow**, pick that tag under "Use workflow from" and run it.
3. Download the run's artifact (`ruedi-store-v0.1.0`) and upload the `.msixbundle` in it to a new submission in Partner
   Center. It's unsigned on purpose: the Store signs it.

To build the same bundle locally: `pwsh tools/New-StorePackage.ps1 -Version 0.1.0` (this stamps the version into
`Package.appxmanifest`; don't commit that change).
