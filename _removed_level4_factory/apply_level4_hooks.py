import io, os, re, sys
base = sys.argv[1]

def edit(rel, pairs, regex_pairs=()):
    p = os.path.join(base, rel)
    raw = open(p, 'rb').read().decode('utf-8-sig') if raw_bom(p) else open(p, 'rb').read().decode('utf-8')
    bom = raw_bom(p)
    crlf = '\r\n' in raw
    s = raw.replace('\r\n', '\n')
    for a, b, n in pairs:
        c = s.count(a)
        if c != n:
            raise SystemExit(f'{rel}: expected {n} of {a!r}, found {c}')
        s = s.replace(a, b)
    for pat, b in regex_pairs:
        s, k = re.subn(pat, b, s, count=1, flags=re.S)
        if k != 1:
            raise SystemExit(f'{rel}: regex not found {pat!r}')
    if crlf:
        s = s.replace('\n', '\r\n')
    data = s.encode('utf-8')
    if bom:
        data = b'\xef\xbb\xbf' + data
    open(p, 'wb').write(data)
    print('edited', rel)

def raw_bom(p):
    return open(p, 'rb').read(3) == b'\xef\xbb\xbf'

edit('Level/Level2Arena.cs', [
    ('// Level 5 desert targets, Level 4 factory targets, & Level 3 sandbag walls first',
     '// Level 5 desert targets, Level 4 graveyard targets, & Level 3 sandbag walls first', 1),
    ('L4Crusher.TryBulletHit(p, step) || L4SecurityShutter.TryBulletHit(p, step, damage) ||\n                   L4MutantWalker.TryBulletHit(p, step, damage) || L4FactoryBoss.TryBulletHit(p, step, damage) ||',
     'Level4Graveyard.TryBulletHit(p, step, damage) ||', 1),
    ('            L4SecurityShutter.BlastNear(at, radius);\n            L4MutantWalker.BlastNear(at, radius);\n            L4FactoryBoss.BlastNear(at, radius);\n',
     '            Level4Graveyard.BlastNear(at, radius);\n', 1),
])

edit('Level/EndlessRoadManager.cs', [
    ('open curbs inside Level 4 factory & Level 5 desert', 'open curbs in the Level 4 graveyard & Level 5 desert', 1),
    ('!Level4Factory.IsActive && !Level5Desert.IsActive', '!Level4Graveyard.IsActive && !Level5Desert.IsActive', 1),
    ('(Level4Factory.IsActive ? (Level4Factory.FloorMaterial ?? roadMat) : roadMat)', '(Level4Graveyard.IsActive ? (Level4Graveyard.FloorMaterial ?? roadMat) : roadMat)', 1),
    ('            if (Level4Factory.IsActive)\n            {\n                Level4Factory.BuildSegmentSides(natureRoot.transform, SEGMENT_LENGTH);   // Level 4: factory floor + walls',
     '            if (Level4Graveyard.IsActive)\n            {\n                Level4Graveyard.BuildSegmentSides(natureRoot.transform, SEGMENT_LENGTH);   // Level 4: graveyard banks, fence, tombstones', 1),
])

edit('Level/EndlessRoadManager.Bridge.cs', [
    ('!Level4Factory.IsActive', '!Level4Graveyard.IsActive', 1),
    ('// Level 4 is factory, Level 5 is desert sandstorm', '// Level 4 is the graveyard, Level 5 is desert sandstorm', 1),
])

edit('Crowd/ZombieRoadWaveSpawner.cs', [
    ('MobControl.Level.Level4Factory.ResetRun();', 'MobControl.Level.Level4Graveyard.ResetRun();', 1),
    ('            if (currentLevel == 5 && MobControl.Level.Level4Factory.IsActive)\n            {\n                yield return Level4FactoryRoutine();   // Level 4 "Factory Conveyor"',
     '            if (currentLevel == 5 && MobControl.Level.Level4Graveyard.IsActive)\n            {\n                yield return Level4GraveyardRoutine();   // Level 4 "Haunted Graveyard"', 1),
    ('            if (content == 7 || content == 8 || content == 9) Resources.LoadAll("Level6");\n',
     '            if (content == 5)\n            {\n                // Level 4 Grave Lord: own model if present, else the Level 3 brute in a ghostly skin\n                Resources.LoadAll("Level3/Brute");\n                MobControl.Level.L8Rig.Prewarm("Level4/GraveLord", 4.1f);\n            }\n            if (content == 7 || content == 8 || content == 9) Resources.LoadAll("Level6");\n', 1),
])

edit('UI/ZombieRunnerUIManager.cs', [
    ('"TOXIC INFESTATION",', '"HAUNTED GRAVEYARD",', 1),
    ('// Level 4 "Factory Conveyor" (content 5) too (Level4Factory)', '// Level 4 "Haunted Graveyard" (content 5) too (Level4Graveyard)', 1),
    ('MobControl.Level.Level4Factory.SetActive(contentLevel == 5);', 'MobControl.Level.Level4Graveyard.SetActive(contentLevel == 5);', 1),
    ('bool factoryLevel = contentLevel == 5;', 'bool graveyardLevel = contentLevel == 5;', 1),
    ('Level 4 factory hall (5)', 'Level 4 graveyard night (5)', 1),
    ('desertLevel ? 6 : factoryLevel ? 5 :', 'desertLevel ? 6 : graveyardLevel ? 5 :', 1),
    ('else if (factoryLevel) l1Cam.SetCameraParameters(MobControl.Level.Level4Factory.CAMERA_OFFSET, MobControl.Level.Level4Factory.CAMERA_ROTATION);',
     'else if (graveyardLevel) l1Cam.SetCameraParameters(MobControl.Level.Level4Graveyard.CAMERA_OFFSET, MobControl.Level.Level4Graveyard.CAMERA_ROTATION);', 1),
    ('factoryLevel ? MobControl.Level.Level4Factory.CAMERA_FIT_HALF_WIDTH', 'graveyardLevel ? MobControl.Level.Level4Graveyard.CAMERA_FIT_HALF_WIDTH', 1),
])

GRAVE = '''            if (level == 5)
            {
                // Level 4 "Haunted Graveyard": moonlit night, cold violet-blue mist
                CaptureCustomAtmosphere(mainCam);
                Color graveNight = new Color(0.09f, 0.10f, 0.19f, 1f);
                if (mainCam != null)
                {
                    mainCam.clearFlags = CameraClearFlags.SolidColor;
                    mainCam.backgroundColor = graveNight;
                    mainCam.farClipPlane = 115.0f;
                }
                RenderSettings.skybox = null;
                RenderSettings.fog = true;
                RenderSettings.fogColor = graveNight;
                RenderSettings.fogStartDistance = 24.0f;
                RenderSettings.fogEndDistance = 92.0f;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.44f, 0.50f, 0.76f, 1f);
                RenderSettings.ambientEquatorColor = new Color(0.32f, 0.35f, 0.50f, 1f);
                RenderSettings.ambientGroundColor = new Color(0.19f, 0.21f, 0.24f, 1f);
                RenderSettings.ambientIntensity = 1.08f;
                if (sun != null)
                {
                    sun.color = new Color(0.66f, 0.75f, 1.0f, 1f);
                    sun.intensity = s_defaultSunIntensity * 0.78f;
                }
                return;
            }

            if (level == 6)'''
edit('Level/NewRoadBuilder.cs', [], [(r'            if \(level == 5\)\n            \{\n                if \(!s_l4SavedAtmosphere\).*?\n                return;\n            \}\n\n            if \(level == 6\)', GRAVE)])
