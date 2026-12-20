"""Rebuild VanaGear data from a trusted server checkout. Pass --check to report drift without writing."""
import argparse
import shutil
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

import build


def generate(server, work):
    # Server codegen writes Lua back into its own source tree. Give it isolated inputs
    # so even a failed --check leaves the developer's checkout untouched.
    shutil.copytree(server / 'tools/codegen', work / 'tools/codegen')
    (work / 'tools/__init__.py').touch()
    inputs = [p for p in (server / 'data').rglob('*.yaml') if not p.is_relative_to(server / 'data/zones')]
    inputs.extend(server.glob('modules/*/data/*.yaml'))
    for source in inputs:
        target = work / source.relative_to(server)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, target)
    subprocess.run([sys.executable, '-B', '-m', 'tools.codegen', 'build'], cwd=work,
                   check=True, stdout=subprocess.DEVNULL)
    output = work / 'output'
    if not (work / 'scripts/enum/mod.codegen.lua').is_file():
        raise RuntimeError('Server codegen did not produce mod.codegen.lua')
    old = build.OUT
    try:
        build.OUT = output
        build.main(server, work)
        build.extras(server, work)
    finally:
        build.OUT = old

    # Validate the original SQL before generating the matching client table from a private copy.
    tool = Path('tools/vanadreams/build_unity_rank_gear.py')
    for source in (tool, tool.with_name('unity_rank_gear.tsv'), Path('sql/item_latents.sql')):
        (work / source).parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(server / source, work / source)
    subprocess.run([sys.executable, str(work / tool), '--check'], check=True)
    subprocess.run([sys.executable, str(work / tool), '--vanagear-output', str(output / 'unity_rank.lua')], check=True)
    return output


def compare(output, destination, check):
    changed = []
    generated = sorted(output.glob('*.lua'))
    for source in generated:
        target = destination / source.name
        before = target.read_text(encoding='utf-8') if target.exists() else None
        after = source.read_text(encoding='utf-8')
        if before != after:
            changed.append(source)
            print(f"{'changed' if before is not None else 'missing'} {source.name}")
    print(f'{len(changed)} of {len(generated)} generated tables differ')
    if check:
        return int(bool(changed))
    destination.mkdir(parents=True, exist_ok=True)
    for source in changed:
        shutil.copyfile(source, destination / source.name)
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('server', type=Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    with TemporaryDirectory() as temp:
        output = generate(args.server.resolve(), Path(temp))
        return compare(output, build.OUT, args.check)


if __name__ == '__main__':
    sys.exit(main())
