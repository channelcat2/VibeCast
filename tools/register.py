"""Puts a version of a plugin in plugins/registry.json. Used by plugin.ps1."""
import json, sys

registry, manifest, repo, url, sha256, size, *changes = sys.argv[1:]
with open(registry, encoding='utf-8-sig') as f: all_ = json.load(f)
with open(manifest, encoding='utf-8-sig') as f: m = json.load(f)
entry = next((p for p in all_['plugins'] if p['id'] == m['id']), None)
if entry is None: all_['plugins'].append(entry := {'id': m['id'], 'versions': []})
versions = [v for v in entry['versions'] if v['version'] != m['version']]
versions.insert(0, {'version': m['version'], 'api': m['api'], 'url': url, 'sha256': sha256, 'size': int(size), 'requires': m.get('requires', {}), 'changes': changes})
entry.update(name=m['name'], description=m['description'], repo=repo, author=repo.split('/')[3], icon=m.get('icon'), versions=versions)
with open(registry, 'w', encoding='utf-8', newline='\n') as f: json.dump(all_, f, indent=2, ensure_ascii=False); f.write('\n')
