"""Makes an installable package of a built app, from any released one: pack.py <released nupkg> <app folder> <version> <new nupkg>. For cases.ps1."""
import hashlib, os, re, sys, zipfile
source, app, version, out = sys.argv[1:5]
# These come from the packer and not from the build, so they stay those of the released package.
packed = {'sq.version', 'Squirrel.exe', 'VibeCast_ExecutionStub.exe'}
with zipfile.ZipFile(source) as z, zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED, compresslevel=1) as o:
    for n in z.namelist():
        if n.startswith('lib/app/') and os.path.basename(n) not in packed: continue
        b = z.read(n)
        if n.endswith('.nuspec') or n.endswith('sq.version'): b = re.sub(rb'<version>[^<]*</version>', b'<version>' + version.encode() + b'</version>', b)
        o.writestr(n, b)
    sums = []
    for d, _, files in os.walk(app):
        for f in files:
            p = os.path.join(d, f); r = os.path.relpath(p, app).replace('\\', '/')
            b = open(p, 'rb').read(); sums.append(hashlib.sha256(b).hexdigest().upper() + ' ' + r); o.writestr('lib/app/' + r, b)
    o.writestr('lib/app/files.sha256', '\n'.join(sums) + '\n')
