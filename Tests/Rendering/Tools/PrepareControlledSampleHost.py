"""Generate a test host with an explicit sample-count override from a snapshot."""
import argparse
import hashlib
import json
from pathlib import Path


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def replace_once(text, before, after):
    if text.count(before) != 1:
        raise ValueError('Expected one source anchor: ' + before)
    return text.replace(before, after, 1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('snapshot', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    source = args.snapshot / 'Tests/Rendering/HostCapture'
    args.output.mkdir(exist_ok=False)
    program = (source / 'Program.cs').read_text(encoding='utf-8-sig')
    anchor = 'var ctx=game.Context; var plan=ctx.Rendering;'
    program = replace_once(program, anchor, anchor + '\n                int originalSamples=plan.Samples; plan.Samples=2;')
    program = replace_once(program, 'new {scene=scene.Scene,plan.Samples,',
                           'new {scene=scene.Scene,originalSamples,plan.Samples,')
    (args.output / 'Program.cs').write_text(program, encoding='utf-8')
    (args.output / 'Luo.Rendering.HostCapture.csproj').write_bytes(
        (source / 'Luo.Rendering.HostCapture.csproj').read_bytes())
    metadata = dict(scope='Test host only, explicit 2x samples',
                    sourceProgramSha256=digest(source / 'Program.cs'),
                    generatedProgramSha256=digest(args.output / 'Program.cs'),
                    projectSha256=digest(args.output / 'Luo.Rendering.HostCapture.csproj'))
    print(json.dumps(metadata, indent=2))


if __name__ == '__main__':
    main()
