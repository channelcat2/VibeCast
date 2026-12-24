"""Makes the map of titles again, src/VibeCast.Core/Atlas/atlas.br: make.py <work folder>

All facts are from Wikidata and belong to everybody (CC0). Needs Python with numpy, scipy, scikit-learn, numba and Pillow, and node for packing.
What was fetched stays in <work folder>/atlas, so a second run asks Wikidata only for what is missing. Delete that folder for the facts of today.
AtlasTests check the result.
"""
import subprocess
import sys
from pathlib import Path

here = Path(__file__).resolve().parent
work = Path(sys.argv[1]).resolve()
(work / "atlas").mkdir(parents=True, exist_ok=True)
for step in "fetch labels known likeness grid pack names write".split():
    print("----", step, flush=True)
    subprocess.run([sys.executable, here / f"{step}.py"], cwd=work, check=True)
out = here.parents[1] / "src/VibeCast.Core/Atlas/atlas.br"
subprocess.run(["node", "-e", """
const z = require('zlib'), f = require('fs'), [from, to] = process.argv.slice(1)
f.writeFileSync(to, z.brotliCompressSync(f.readFileSync(from), { params: { [z.constants.BROTLI_PARAM_QUALITY]: 11, [z.constants.BROTLI_PARAM_LGWIN]: 24 } }))
""", work / "atlas/raw.bin", out], check=True)
print(out, out.stat().st_size)
