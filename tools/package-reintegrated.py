"""Package the new DLL with verified official 3.2.0 Windows assets, never ThunderKit's stale staging files."""
import argparse, hashlib, json, re, zipfile
from pathlib import Path

root = Path(__file__).resolve().parent.parent
out = root / 'artifacts/Reintegrated'
parser = argparse.ArgumentParser()
parser.add_argument('--upstream-zip', type=Path, required=True)
args = parser.parse_args()
expected = '762a502803eaea6261eea4aaec3f9b5c38a3bed842c1c0b7598cd8bf7a92981e'
sha = lambda data: hashlib.sha256(data).hexdigest()
assert sha(args.upstream_zip.read_bytes()) == expected, 'Expected the official 3.2.0 Windows release ZIP'
assert '오류 0개' in (out/'build.log').read_text(encoding='utf8') or '0 Error(s)' in (out/'build.log').read_text(encoding='utf8')
tests = int(re.search(r'(\d+) integration checks passed', (out/'test.log').read_text(encoding='utf8'))[1])
effects = int(re.search(r'(\d+) gameplay presentation checks passed', (out/'presentation-test.log').read_text(encoding='utf8'))[1])
sliders=int(re.search(r'(\d+) native slider lifecycle checks passed', (out/'native-slider-test.log').read_text(encoding='utf8'))[1])
assert tests >= 191 and effects >= 21 and sliders >= 8
files = {}
with zipfile.ZipFile(args.upstream_zip) as upstream:
    assert upstream.testzip() is None
    for info in upstream.infolist():
        if info.is_dir() or info.filename.endswith(('TUFHelper.dll', 'TUFHelper.pdb')): continue
        assert info.filename.startswith('TUFHelper/') and '..' not in Path(info.filename).parts
        files[info.filename] = upstream.read(info)
files['TUFHelper/TUFHelper.dll'] = (out/'netstandard2.1/TUFHelper.dll').read_bytes()
glyph=out/'native-glyphs/tuf_native_glyphs.bundle'
glyph_audit=json.loads((glyph.parent/'glyph-audit.json').read_text(encoding='utf8'))
assert sha(glyph.read_bytes())==glyph_audit['bundleSha256'] and glyph_audit['sameTypefaceAsCurrentUI']
files['TUFHelper/win/tuf_native_glyphs.bundle']=glyph.read_bytes()
files['TUFHelper/MULTIPLAYER.md'] = (root/'MULTIPLAYER.md').read_bytes()
files['TUFHelper/INSTALL.txt'] = (
    'Close the game. Copy the entire TUFHelper folder into Mods/TUFHelper.\r\n'
    'Replace BOTH TUFHelper.dll and the win folder. Keep your Settings.json and downloaded charts.\r\n'
    'All multiplayer participants should install this build.\r\n'
    'The package uses official 3.2.0 Windows bundles, not ThunderKit/AssetBundleStaging.\r\n'
    'Includes the same native font data for missing Hangul glyphs. Copy win/tuf_native_glyphs.bundle too.\r\n'
    'Real two-client Steam and in-game visual/audio checks are still pending.\r\n'
).encode('utf8')
manifest = dict(build='3.2.0.Multiplayer.VoteMonochrome', baseCommit='3a73f6fea59a8f15b42228133774f1d6d9577c0b', protocol=9,
    upstreamRelease='https://github.com/coyami-ke/TUFHelper/releases/tag/v3.2.0', upstreamZipSha256=expected,
    startupIntro=False, centeredFrontMenu=True, rectangularMenu=False, connectedDiagonalMenu=True, staggeredMenuEntry=True, nativeFooter=True, nativeFonts=True, sameTypefaceHangulRepair=True,
    originalBackground=True, hoverArtworkScaleX=1.045, hoverArtworkScaleY=1.025, stableSlantedPointerTargets=True, hoverLightSweep=True, pressFeedback=True,
    menuWidth=740, uniformRowHeight=92, uniformLabelSize=44, uniformIconSize=48, nativeSurfaceColors=True, idleSurfaceAlpha=60/255, hoverSurfaceAlpha=80/255,
    hoverSweepEase='InOutCirc', hoverSweepPeriodSeconds=2, hoverSweepLoopsWhileFocused=True,
    compactMenuHeight=460, entryWaitsForWipe=True, menuOnlyFooterActionsHidden=True, backLeavesRoom=True, judgementControlsLocked=True, detailedResultDelayMs=3000, coordinatedResultDeadline=True,
    autoReadyAfterGameLoad=True, sharedStartCountdownMs=3000, nativeCountdownPrompt=True, extraGameBanners=False, lobbyPlayerColumnLabels=False,
    skipVoteHoldSeconds=2, skipVoteWindowMs=10000, skipVoteThreshold='ceil(activeRoundPlayers/2)', skipVoteHostAuthoritative=True, skipVoteSound='NotificationIn',
    skipVoteStyle='black-and-white', skipVotePanelAlpha=.88, skipVoteTextColor='#FFFFFF', skipVoteTimerColor='#FFFFFF',
    integrationChecks=tests, effectsPacketChecks=effects, nativeSliderChecks=sliders,
    realTwoClientVerified=False, files={name:sha(data) for name,data in files.items()})
files['TUFHelper/MultiplayerBuild.json'] = json.dumps(manifest, indent=2).encode('utf8')
target = out/'TUFHelper.3.2.0.Multiplayer.VoteMonochrome.zip'
with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
    for name,data in files.items(): archive.writestr(name,data)
with zipfile.ZipFile(target) as archive:
    assert archive.testzip() is None
    for name,data in files.items(): assert archive.read(name) == data, name
(out/'package-audit.json').write_text(json.dumps(manifest,indent=2), encoding='utf8')
print(f'Verified {len(files)} files. {target}')
print('DLL SHA256: '+manifest['files']['TUFHelper/TUFHelper.dll'])
