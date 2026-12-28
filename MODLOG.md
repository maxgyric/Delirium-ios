# Delirium Sandbox: journal

Goal: a Unity game for iOS (iPhone 15 Pro, iOS 27) on Delirium's ragdoll, a sandbox with a Hero mode later. No Mac:
built by GitHub Actions (repo Delirium-ios, private), installed with Sideloadly / AltStore. Personal use; the game's
files (default.xex, the three exported files, the archives) are picked by the launcher and never in the repo.

## Stage 1: the sandbox on PC (Unity 6000.3.28f1, built-in render pipeline, old Input Manager, IMGUI)
- Delirium's Unity package 0.7.0 embedded in Packages/ (from delirium-physics-0.7.0/crates/delirium-sdk/bindings/unity)
  with two changes: `Native.Dll` is "__Internal" on iOS (a static library), FindObjectsOfType -> FindObjectsByType.
  delirium_physics.dll (x64) from delirium-unreal-plugin-0.7.0-windows; its 183 nm_ exports match Delirium.cs.
- The package wants a skinned mesh whose bones it knows by name, under an object with an Animator. Mannequin.cs makes
  one in code: Mixamo's names (checked against nm_rig_part_for_name on the Linux build: Hips 0 ... RightHand 20; the
  toes -1), identity bone rotations, T-pose bind, capsules weighted to one bone each (winding checked numerically:
  (B-A)x(C-A) outward = Unity's front).
- DeliriumRagdolls reads its fields in Awake: made on an inactive object, fields set, then activated. It disables
  itself when it can't start; the launcher shows the last error logged.
- No animations yet: a man stands because he's ragdolled with bodyBalance from the start. Down for 1.6 s and still
  (LyingFor > 0.5, or down 4.5 s and slow: get_lying didn't always go still in SA): nm.GetUp(owner, 0.001), then our
  own blend (1.25 s) of the hips' world pose and every bone's local rotation into the standing pose, then ragdolled
  again. GTA IV's get-up clips come with Hero (delirium_anim).
- Not compiled by Unity here (no editor): Game.cs and Mannequin.cs type-checked with mcs against hand-written stubs
  of the Unity calls they use, so no local functions or foreach deconstruction in them.

## Next
- Stage 2: GitHub Actions: cargo build --target aarch64-apple-ios (staticlib; crate-type needs "staticlib"), Unity
  iOS build (game-ci, a Unity licence in the repo's secrets), xcodebuild unsigned .ipa. The launcher on iOS: a
  document picker for default.xex and the three files, copied into the app's Documents.
- Stage 3: touch polish. Stage 4: Hero (delirium_anim for iOS, the game's anim archives on the phone).

## Stage 1b: the menu (after the Playroom's side panel)
- User: stage 1 works in the editor ("круто"); wants the Playroom's menu. Read delirium-room/src/main.rs: NAV = Scene,
  Character, Reactions, Parameters, Interact, Graphics, Audio/Video, Inspect, Help; its reaction buttons are console
  lines ("bodyBalance start=true", "upperBodyFlinch start=true pos=...") which the Unity package takes as
  nm.React(owner, line) (vectors in NM space: Unity's x, z, y).
- Menu.cs (partial class Game; IMGUI GUILayout panel on the right, "Menu" in the top bar): Scene (pause, speed,
  ice floor through the colliders' PhysicsMaterial + everyone re-taken, people), Character (next / reset here / reset
  pose, the 13 bodies via SetBody, strength, jump / dive / tase, sever with the limb's bone scaled to zero, get-up,
  unlimited health, weak muscles, head shots), Reactions (the Playroom's 20 + STOP all, step limit, fire reaction,
  dive when shot at, the 9 extra reactions as SetReactions bits), Parameters (DeliriumRagdolls.Messages(), search,
  changed only, SetOverride for everyone, reset), Interact (tool, push strength, weapons, blast, impact tests: pushes,
  3 m and 12 m drops, explosion), Inspect (State), Console (any message line, a log), Help.
- The man you control = the last one clicked (the camera follows him). Each ragdoll is a new NM body, so the
  menu's per-body settings are put on again (Outfit) every time he's taken.
- The Playroom's tunables for Drunk / Lean / Stay upright aren't in the SDK: leanAmount 0.12 / 0.3 here, defaults else.
- Not here yet: thrown objects, taxis, stages, graphics tabs, replay, lines tied to the map, the IMGUI panel's
  finger scrolling (stage 3).

## Stage 1c: Hero (GTA IV's clips), sticks, drunk
- User: "add hero" with GTA IV's animations, a Drunk button, sticks, Jump / Aim / Drunk buttons; in that mode only
  Reset and Menu stay (the gun is picked in the menu).
- GtaAnim.cs: P/Invoke of delirium_anim (the CS Delirium library, 64-bit build: build-anim.bat ->
  Assets/Plugins/x86_64). It is given the mannequin's skeleton under GTA's names (Hips = Pelvis, LeftUpLeg = "L Thigh",
  ...; its key() strips spaces) in its right-handed Z-up space (Unity's y and z swapped; rotations (-x, -z, -y, w)),
  and returns poses facing +X: on the bones through Euler(0, yaw - 90, 0). The mannequin got a Spine3 (GTA has four
  spine bones; Delirium maps Spine3 to part 10). Loaded on a thread from the exe's folder, else the Playroom's copy.
- Hero.cs: the CS hero's logic again: Gait() (walk / run blended by speed, strides synced), strafes in 8 sectors
  while aiming, jump (take off / in air / land / on the spot), the gun's aim (holster_2_aim's last frame) on the
  upper body bent with the camera's pitch, 0.2 s cross-fades. He moves kinematically (capsule cast + ground ray).
  Mode 0 clips, 1 knocked (Delirium till he's up; a fall faster than 8.5 m/s is a high fall), 2 drunk (a balancing
  ragdoll: lean + a push on the hips toward the stick up to 1.6 m/s, armsOutOnPush overrides off; nm.Jump).
- Getting up: GTA IV's get_up / get_up_back (get_up_fast, da_pose_root) for every man when the clips are loaded
  (the yaw and place fitted as in SA Delirium's StartClip), else the plain blend.
- Still unverified in Unity: all of the above was type-checked with mcs against stubs only.

## Stage 1d: the hero's first run (user's list of 8)
- delirium_anim built (after build-anim.bat learnt to find Visual Studio: vcvars64; the user's VS 2026 needed the C++
  workload). The hero walks on GTA IV's clips.
- Drunk did nothing: the package's SetOverride after ClearOverrides throws (Overridden[owner] is null, TryGetValue
  true, list.RemoveAll on null). Patched in our copy (|| list == null).
- "Aim leaves the camera in the air" and the guns "unnamed, not working": DeliriumRagdolls.WeaponNames() returns
  nulls (its Str() helper expects the length back; nm_weapon_get returns 0), so weapons[i].ToLowerInvariant() threw
  in HeroPose and LateUpdate never reached the camera. Now our own table (kGuns: pistol, deagle, smg, ak47, shotgun,
  sniper) loaded with DeliriumRagdolls.LoadWeapons, names and labels ours; the shotgun through nm.Shotgun.
- A man dropped from 12 m hung in the air: the package's Ground() casts 5 m down, else takes his lowest bone as the
  ground and adds a floor there. 500 m in our copy.
- Right (look) stick removed: the camera is a drag anywhere. Sprint button (hold; Left Shift): walk / run / sprint are
  three gaits each on its own clip (a light stick walks, a full one runs), no speed blend between them.
- A standing jump's landing: jump_on_spot now plays out from where it was held (it was cut at 30%: a jerk into idle).
- Reactions and console lines on the hero: he goes Drunk for them (a ragdoll you steer) instead of "knocked".
- Gun models: boxes parented to RightHand (gun space +X barrel, +Y top; on the hand rotated Euler(90,0,0): assumes
  the hand bone's +Z is up while aiming: to check on a screenshot). A muzzle flash; fire rate per gun.

## Stage 1e: the user's second list (9)
- Reactions / console lines as the hero go to every other man, never to him.
- Drunk on a stair's top walked on an invisible floor: the package always adds a 100 m floor at the ground under
  him. In our copy: only when no level triangles were read; the level is read within 80 m (was 15).
- Drunk in a jump threw him far: the push through the hips (heroVel * 35). Now the hero has a Rigidbody (kinematic,
  no gravity) made non-kinematic with his velocity just before nm.Ragdoll: the package starts the ragdoll with it.
- Long guns: move_rifle / jump_rifle sets while one is in hand; an aim clip per gun (handgun, deagle, mp5k, ak47,
  shotgun, rifle).
- The gun's barrel: set in the world every frame (LookRotation): at the camera's far point while aiming, along the
  forearm otherwise. No dependence on the hand bone's roll.
- Arms half out at rest (screenshot: ~23 degrees below level): the fitted body takes the bind pose as its own, and
  ours was a T. Mannequin.ArmDrop = the game man's own upper-arm angle (nm_build_part_frame 14 -> 15 of the loaded
  build), the arm's joints and capsules swung down by it in the bind pose. A guess to confirm on a screenshot.
- Fire: its button only (top left) or F; a touch on empty screen only turns the camera.
- Jumps: a standing jump is jump_on_spot from start to end with him on the ground (the clip lifts him itself; it
  was also lifted by our physics: a jerk at the landing). A moving jump is the in-air clip alone; the take-off and
  landing clips (they carry him along the ground: a slide and a snap back, and a forward landing while he backed
  away aiming) aren't played.

## Stage 1f: sounds, gun push, unlimited health, drunk in the air
- User: stage 1e all good. Then: Drunk pressed in a jump hit "something invisible" or fell through the ground; the
  shotgun threw a man "a kilometre"; unlimited health didn't hold for NPCs; wants sounds.
- Drunk in the air now waits for the landing (a ragdoll made mid-air starts bodyBalance on nothing). Through the
  ground: since 1e the level's triangles were the only ground (two huge ones for the 80 m box); the package got
  DeliriumRagdolls.SandboxFloor (0 here): a floor at that height under a read level, not at his feet.
- Shotgun: nm_agent_task_shotgun pushes with the table's push for EVERY pellet that strikes (16 x 90 N s). kGuns
  now carries Set / Push / the row's rest; pushes roughly halved (pistol 16, deagle 30, smg 10, ak47 20, sniper 55),
  the shotgun 5 a pellet; "Gun push" slider reloads the table. The camera's kick more than halved.
- Unlimited health: a head shot still killed (the SDK's own rule) and m.Killed followed State.Dead. With it on,
  nm_set_headshot_kills(0) and Shoot() never marks him killed.
- Sounds.cs: all synthesised (a pitch-sliding thump + low-passed noise burst per sound; AudioClip.Create), 12 flat
  AudioSources, volume by distance from the camera, lower pitch in slow motion. Hero: a step twice a gait cycle,
  jump, landing, his gun. Ragdolls: State.Contacts going 0 -> non-zero: a foot while up is a step, anything else an
  impact (louder with speed). Punch, blast, the sandbox's Shoot tool too. "Sound" slider in Scene.

## Stage 1g: fists, the rules made visible, a skin
- Body picker removed from the menu (Strength stays, under "Muscles").
- Ice on the ground did nothing: the SandboxFloor plane (1f) lay on the ground with the plain material. The package
  got SandboxFloorSurface (the ground's collider while ice is on): the floor is then a quad of that material.
- Fists: kGuns[0] (no table row, AimClip -1; the pistol is now index 1 and the default). Fire is "Punch" with them,
  no Aim. GtaAnim.FindPunches lists the game's melee dictionaries (da_dicts "melee", da_dict_clips) into the
  Console and takes up to 4 clips whose names hold punch / jab / cross / hook / uppercut; played on the upper body.
  None found: a procedural jab (right arm to straight ahead and back). The blow lands at 40% of the swing on the
  nearest man in front (nm.MeleeHit 85 N s), the hero turned to him.
- Rules / extra reactions "seemed not to work": the flags were set, but their triggers were missing. Now: shots
  call nm.NearMiss on everyone they pass (the flinch, and the dive with "Dive when shot at"); the hero is the
  attacker (nm.SetAttacker) of whoever he shoots or punches ("Look at who hit him"); "smartFall when dropped" sends
  smartFall on Drop him; "Curl up before getting up" is ours (bodyFoetal for a while, half the time; the SDK's own
  hangs on its get-up timer we don't use); toggling Step limit restarts the balance of everyone standing. Hints under
  each say how to see it.
- Ui.cs: one skin made in code (rounded stretchable textures): dark translucent buttons, accent for the chosen
  one, a panel, chips for the status, box switches instead of IMGUI's toggles, thick slider thumbs and scroll bar,
  the launcher on a card. The menu panel scrolls under a finger (a mostly vertical drag).

- 1g follow-up: a shot man pointed an arm at where the hero had stood: SetAttacker(armed: true) is the SDK's gun threat, and a snapshot. Now only with "Look at who hit him" on, unarmed, refreshed every 0.2 s for 2 s, then cleared (SetAttacker null).
- The pointing was still there: it was nm.NearMiss (1g), not the attacker: upperBodyFlinch + headLook alwaysLook at where the bullet passed, never stopped. Near misses now only with "Dive when shot at" on, and the flinch and look are stopped after 1 s.

## Stage 1h: your own characters and maps from .glb files
- User: models rigged at Mixamo for the hero and for the NPCs, and maps with the model's own collision, picked
  from files on the phone.
- No package for it: Glb.cs is our own reader (plain C#; JSON to dictionaries, accessors to arrays; tested here
  under mono on a hand-made skinned .glb: interleaved views, ubyte joints, normalized weights, mat4, an image).
  GlbScene.cs builds the objects (X mirrored: points (-x,y,z), rotations (x,-y,-z,w), matrices S M S, winding
  turned, v = 1 - v), skinned meshes with their bones and bind poses, base colour + texture on clones of the
  sandbox's own Standard material (a shader the build has; glTFast's shaders would need shipping).
  Not read: .gltf with outside files, Draco / meshopt, sparse accessors, KTX2; alpha is opaque.
- A model becomes a Mannequin (MannequinModel.cs): the same 23 bones found by name (mixamorig: prefix or none;
  Delirium's own nm_rig_part_for_name takes them too: checked), dummies for Spine3 and missing toes. Prepare():
  faced +Z (left leg on the left), scaled to a man if it isn't one (cm files), feet on the ground, limbs laid along
  the mannequin's own lines (the reference pose: arms at ArmDrop), every skinned mesh re-bound to that pose by
  skinning it by hand (Delirium fits its body to the bind pose). The clips, worked out for the mannequin, go on as
  world rotations: bone = turn * pose.R * Ref (Ref: the bone's rotation in the reference pose), hips' travel x Scale.
- Maps: every mesh gets a MeshCollider; the old boxes go; DeliriumRagdolls.SandboxFloor under the map's lowest point,
  SandboxLevelRadius 30 m (the package read 80 m round each new ragdoll); the men at a node named Spawn, else on top
  of the map's middle; x10 / /10 scale buttons (and /100 by itself for a map thousands of units big).
- Files: a folder (Application.persistentDataPath by default; on a PC any path typed), listed in the menu's Files
  tab with Hero / Everyone else / Map on each .glb; the last choice of each is loaded again at the start.
- Stage 2 must add to Info.plist: UIFileSharingEnabled and LSSupportsOpeningDocumentsInPlace, so the app's folder
  shows in Files ("On My iPhone") and the user can copy default.xex, the three data files, the anim archives and
  the .glb files there. No native file picker is needed.
- Not run in Unity: type-checked against stubs only. The parts most likely to need a look: the mirror of skinned
  meshes, Rebind, the clips on a model whose bones have their own axes.
- 1h bug: the first man stood half a metre up from the start: HomeOf cast a ray at boxes made in the same frame (to the physics still unit cubes at the origin). SyncTransforms after BuildLevel; HomeOf only casts on a loaded map.
- A model worked ("a bit crooked"): glossy (now _Glossiness 0.05, _Metallic 0), the gun grew (it was under the hand bone, which carries the model's scale: now under the root), and it "can't enter the ragdoll" (reason unknown: the Console isn't visible from here). Game.StartLog: sandbox-log.txt beside the project (persistentDataPath in a build) with every warning / error and the [Delirium] [NM] [Hero] [Sandbox] lines, to read it ourselves.
- sandbox-log.txt: a model isn't taken: "nm_build_fit: joints not finite, or a joint on its parent's" (a plain Mixamo skeleton). Suspect: the package's Bind() inverts the meshes' bind poses (every scale of the model's tree in them). The package got SandboxBind (a delegate): a loaded model answers with its reference pose (captured unscaled at FromTemplate). On failure the bind positions are logged (BindReport).
- Drunk across a big map fell through it away from where he became a ragdoll: the package reads the level once, round the ragdoll's first place (SandboxLevelRadius, 30 m on a map). Doll.SandboxFollow (the package; world no longer readonly): once the hips are half the radius from where its world was read, a new world is read round them (Level + the floor, factored out as Floor()), the old one let go (destroyed with its last ragdoll). Called each frame before the steps (synchronous: safe to swap).

## Stage 1i: maps that look like Sketchfab's
- User: a Minecraft village map looks good on Sketchfab, dull in the game (screenshots: darker, blurred texels,
  leaves solid, hard shadows). Asked whether Gemini's fixes (URP SSAO, Point filter, smoothness 0, alpha clipping,
  Linear + tonemapping) can be done on the phone: they're all ours to do in code, once, for every map.
- Assets/Shaders/DeliriumLit.shader (built-in surface shader, Lambert, addshadow): texture x colour x vertex colour,
  clip(a - _Cutoff), [_Cull]. Resources/DeliriumLit.mat made by ProjectSetup (ships the shader). GlbScene: COLOR_0
  read into mesh.colors (white without), alphaMode MASK at alphaCutoff / BLEND at 0.5 / OPAQUE 0, doubleSided ->
  _Cull 0.
- Pixel textures: Point filter, no aniso; on by itself when most of the map's textures are <= 256 px; a switch in Files.
- Light: Trilight ambient (sky 0.78/0.84/0.95, equator 0.66/0.68/0.66, ground 0.42/0.40/0.36), sun 1.05, shadow
  strength 0.55. PlayerSettings.colorSpace = Linear (ProjectSetup).
- Not done: SSAO / ACES (the Post Processing package; heavy on a phone): later, as a switch, if wanted.
- Shader not compiled here (no Unity): to check in the editor first.
- Ragdolled high in the air (a long fall on the clips), he flew and jumped about: SandboxFollow measured from the world's ground spot, so a ragdoll made 15+ m above the ground re-read its level every frame of the fall. Now from where its hips were when the level was read (Doll.readAt).
- Noclip for the hero (top bar, or N): flies through everything along the camera's look, Jump = Up and Drunk = Down while it's on (Space / Ctrl or C), Sprint x3; off: he falls from there. Getting ragdolled turns it off. (The fall-from-height bug isn't fixed: readAt didn't do it; still open.)
- Falling: any ragdoll (the hero drunk or knocked, a thrown NPC) dropping faster than 5.5 m/s with no ground within 2.5 m under the hips gets GTA IV's highFall once (nm.HighFall, player for the hero), till he stops coming down; the drunk steering pauses meanwhile.
- sandbox-log: on the 647k-triangle village map each ragdoll start and each "level read again" took ~1 s (the package copied and moved every vertex of the map's meshes at each read): hitches in which the falling ragdoll seemed to jump. Doll.Cached: a mesh collider's world triangles once (again if moved or rescaled), in 8 m cells (bigger ones in a list); Level reads only the cells within reach. Warmed as the map loads (SandboxWarm).
- 1i follow-up: Unity refused to compile: the cache's loop variable "tc" clashed with the terrain case's pattern variable "tc" in the same switch (CS0136; mono's parser can't read the package, so it wasn't caught here). Renamed. A model hero Delirium refuses is no longer asked again every frame of a fall (heroRefused).
- Still red: SandboxWarm called Doll.Warm, but inside DeliriumRagdolls "Doll" is a method (the package itself writes global::Delirium.Ragdoll.Doll there). Fixed. Assets/CompileLog (its own Editor-only asmdef): compiler errors to compile-log.txt beside the project, readable from here once it has loaded once.
- Models refused by Delirium ("a joint on its parent's"): our dummy Spine3, an empty child of Spine2 at its very place, which Delirium maps to its own spine part. No dummy now: Bones[Spine3] is Spine2 itself (the clips' Spine3 rotation lands on it after Spine2's); the aim bends it once.
- More skeletons (Rigs.cs): each skinned bone told by the words in its name (camelCase / _ / . / digits split; noise words like mixamorig, bip, skel, def, j, c dropped; l/left r/right the side), the highest one in the tree per Mixamo bone, the hips else the thighs' parent, the spine = the bones between the hips and the neck (or head): 1-3 of them Spine..Spine2, 4+ the first two and the last two. All renamed to Mixamo's names (which Delirium knows); any other bone Delirium would take for a part renamed auxN. Missing Spine1-3 = the one below, Neck = the head, collarbone = the upper arm. Checked here on 52 names: Mixamo, VRM, ValveBiped, GTA V SKEL_ + RB_/MH_ helpers, Rigify DEF-/ORG-, Unreal, Biped, Unity humanoid. .vrm files listed too.
- The jump on the spot (jump_on_spot, him held in place) removed at the user's ask: every jump leaves the ground, the in-air clip.
- No jump on the spot at all (the user): Jump does nothing unless the stick is pushed (or he is still moving faster than 1 m/s); drunk too.
- The bridge: a commit right after an edit sometimes writes the file as it was before the edit; commit, stage it back, compare, commit again if it differs.
- Lighter maps and models, the same picture: maps static-batched after their colliders (one draw a material; a batched map can't move, so x2 / /2 reads the file again at mapScale, kept in prefs); vertex colours as Color32; OptimizeIndexBuffers; a model's skins with a fixed 5 m box round the hips instead of updateWhenOffscreen (bounds from every vertex every frame); triangle counts by GetIndexCount, not a copy of the array.
- Video (frames looked at): a ragdoll made in a fall dropped through the village's ground and lay on the safety floor under the map; the log: 4 "level read again" in a second. Moving an agent into a new NM world mid-fall threw it about (it keeps the world's triangles in mind between steps). Now one world for good: SandboxFollow adds to it what it hasn't got (given[world]: (collider, cell) pairs; a box or terrain whole, once; a mesh's big triangles once; whole 8 m cells), every 12 m (0.4 R) moved.
- The trace (hips every 0.1 s after a ragdoll is made in a fall): NM speed small, but the hips sank 1-2 m under the village's ground. NM's collision drops a triangle wider than a limit across the ground (collision.rs add_chunk_faces: (hi - lo).truncate().max_element() > kv 73 -> skipped): the map's merged faces (a field as two triangles) weren't there. Level now splits triangles to 4 m across: cells' and boxes' whole (Split), the big list's only the pieces within reach, each piece once a world (SplitNear, givenPieces by its middle to 25 cm). compile-log.txt works (Unity compiled since).
- The user: ragdolls made in the air fall through ground on every map, and in Hello Neighbor (the same Unity package) and CS too, but never in SA. SA Delirium makes its agent at the feet's height now (SABody: feet - 0.08); the package made it at the ground under the hips (nm_agent_create at ground), metres below a falling body. Now at max(ground, the lowest bone).
- Fixed by making the agent at the feet: falls are right ("ideal"). Drunk in the air allowed again (no waiting for the landing). A long fall put him back on his clips at the ground, mid-air: NM still says balancing in free fall. Knocked -> clips and drunk off -> clips now need Landed(): ground within 1.5 m under the hips and not dropping faster than 1.5 m/s.
- Micro-hitches (ragdoll starts, falls): the level read was big (cells 8 m in a +-5 cell cube: 26-38k triangles a read) and made 4 small arrays a triangle. Now: map read radius 14 m (sandbox 20), read again every 0.4 R moved; 4 m cells within R + 12 m in a sphere, each triangle once a world (per-triangle, not per-cell); triangles over 12 m in the big list (pieces near only); boxes by pieces near, once each; Tri writes straight into the lists. Log lines without stack traces (Application.SetStackTraceLogType). The trace lines removed.
- Settings (a tab in the menu and a Settings button on the top bar, kept in prefs): Resolution 40-100% (the main camera into a RenderTexture at the scale, a second camera with cullingMask 0 blitting it in OnRenderImage; IMGUI stays at full size; rays from the screen scaled by ViewRay), Shadows reach 0-150 m (QualitySettings.shadowDistance; 0 turns the sun's shadows off), a frame cap 30 / 60 / 120 (vSync off), Show FPS, Volume (moved from Scene).
- As the hero, a new man (Add one / Add 4 / + Man) stands where the camera looks: the first non-man hit of its ray within 40 m (off a wall 0.5 m back), dropped onto the ground under it, facing the hero; nothing hit means 8 m ahead. Over a map's edge (no ground) he goes to the usual spawn ring.
- Sandbox shooting: an automatic (SMG, AK-47: Gun.Auto, Between < 0.2 s) keeps firing while the click / finger is held, if it started on a man; each shot goes where the pointer is now (a miss is a sound and near misses). Pistols, Deagle, shotgun, sniper: one shot a click as before.
- iPhone build: native/ = delirium-physics 0.7.0 (delirium, delirium-data, delirium-sdk as rlib) + CS-Delirium/anim (rlib) + ios/ (staticlib delirium_ios: ONE Rust static library, since two would each carry a std). blake3 with "pure" (no C, so it builds on Linux). Host build checked: all 193 nm_*/da_* the C# imports are in the archive. Workflow .github/workflows/ios.yml: native (ubuntu, aarch64-apple-ios) -> unity (game-ci v4, ubuntu, BuildIOS.Build, the .a in Assets/Plugins/iOS) -> ipa (macos-15, xcodebuild archive unsigned, Payload zip). BuildIOS: IL2CPP, stripping Minimal, device SDK, iOS 15, landscape; Info.plist: UIFileSharingEnabled, LSSupportsOpeningDocumentsInPlace, CADisableMinimumFrameDurationOnPhone (120 Hz), ITSAppUsesNonExemptEncryption NO. DeliriumRagdolls.cs taken from the PC (Unity's updater: body.linearVelocity).
- Licence: Unity 6 Hub writes only UnityEntitlementLicense.xml (no Unity_lic.ulf), which CI cannot use. The unity job now runs unityci/editor:ubuntu-6000.3.28f1-ios-3 by hand (ci/unity-build.sh): Unity.Licensing.Client --activate-all --include-personal with UNITY_EMAIL / UNITY_PASSWORD, the build, --deactivate-all on exit; cancel-in-progress off so a seat is never left taken.
- First iPhone build OK (run 43301066089, 12 Nov 2026): native ~2 min (aarch64-apple-ios on Linux), Unity ~5 min (Personal seat via the licensing client worked; BuildIOS: Succeeded, 0 errors), Xcode 16.4 on macos-15 ~1 min (ARCHIVE SUCCEEDED, all nm_*/da_* linked). DeliriumSandbox.ipa 13.3 MB. Not yet run on the phone.
- iPhone: "nm_unlock: couldn't get the key that opens default.xex": delirium-data fetches Xenia's xe_xex2_retail_key with `curl`, and an iOS app can't start processes. Now on iOS: config_dir = $HOME/Library/Application Support/delirium (writable), and the game (Game.NeedsKey / FetchKeyThenLaunch) fetches xex_module.cc once with UnityWebRequest, reads the 16 bytes (KeyOf, checked on the real page) and writes xex.key there before nm_unlock.
- UnityWebRequest needs the built-in module com.unity.modules.unitywebrequest (was not in Packages/manifest.json): added.
- Phone fixes: a second finger counted as the right mouse button (Unity's touch-to-mouse) and toggled Aim / orbited: the right button only with no touches. Settings > Buttons size 60-150% (uiZoom times the screen's own scale; applied when the finger lets go). Files: on the phone characters and maps live in Documents/mods (made at start, subfolders searched; loose ones in Documents still listed as "not in mods"); no path box on the phone, a fixed-width one on the PC (a long path widened the menu past the screen, hence the sideways scroll); the menu has no horizontal scroll bar.
- Phone: a Minecraft map came out white (no texture: _MainTex's default). Nothing in the glb/texture code differs between PC and phone, so: the map note now says how many textures loaded and why the first failed one did not (not in the .glb / mime / size / first bytes); a failed LoadImage is retried the plainest way. Also skinWeights Unlimited (the iPhone's Medium quality level bends skins by 2 bones: custom characters).
- Phone: no buttons at all (not even the top strip) — the lower-resolution path: the Present camera's OnRenderImage blit of the view landed over IMGUI on Metal. Present now only clears; OnGUI draws the view texture first (DrawView, Repaint only, identity matrix), the buttons after it.
- Phone: no buttons from the "phone fixes" build on — sandbox-log: every OnGUI "Instantiate: object is null" in BuildSkin (GUI.skin null), with "Could not produce class with ID 115" and "a scripted object has a different serialization layout (Read 40 bytes but expected 8488)" at start: the built-in GUISkin unreadable. The first good builds had no Library cache; the broken ones restored it. Workflow: no Library cache; BuildIOS: stripEngineCode off.
- 13 Nov 2026: confirmed on the iPhone 15 Pro — buttons back (no Library cache, engine code kept), everything works.
- Phone, 13 Nov: "No such file: .../<new container>/Documents/Data/Application/<old container>/Documents/default.xex": iOS gives a reinstalled app a new folder, the saved paths pointed into the old one. Rebase() moves a saved path under this install's Documents. Assets/Plugins/iOS/DeliriumPicker.mm: the Files app's picker (UIDocumentPickerViewController, public.folder / public.item, open mode): Choose folder... in the launcher (both paths to it; a bookmark in NSUserDefaults reopens it each launch); Select model... in Files: .glb / .vrm MOVED into Documents/mods (NSFileCoordinator move; copy + remove where a move is refused). Picker.cs: PathsAtStart, OnPickedFolder, OnPickedModels (UnitySendMessage to "Game").
- 14 Nov 2026: spring bones were unhooked by the folder-picker commit (Models.cs copied over from an older tree): SpringBones.Setup call put back.
- VRChat avatars imported on the phone (Files > Import VRChat avatar): .unitypackage (tar.gz) read by UnityPackage; the avatar = the prefab with a VRC Avatar Descriptor; its menu toggles' effects worked out by running every playable layer's state machines (VrcAvatar). Model: ufbx (Assets/Plugins/iOS/ufbx.c, MIT; fbxblob.c wraps it: meshes in the bind pose, glTF frame, MODIFY_GEOMETRY). Unity's model sub-asset fileIDs are hashed and the .meta lists none (MD4 "Type:Mesh->name0" didn't match): a renderer's mesh = the .fbx mesh named as its object, then by elimination. Skin: the .fbx's inverse bind matrices on the prefab's bones by name (frame differences cancel). Materials: .mat _MainTex/_Color, _Cull 0 = both faces, else Back (the Frenni package's "change Culling to Back"); a material missing from the package: a picture named for it. Humanoid bones renamed to Mixamo's from the .fbx .meta humanDescription. PhysBones -> VRMC_springBone. Writes mods/avatars/<name>.glb + <name>.vrc.json; VrcLook applies toggles per file (saved), parts can be hidden by hand. Tested in the container on Frenni (17 toggles, 346k triangles, 81 PhysBone chains; rendered with three.js: textures, skin, Hair Untied, mic stand right).
- 14 Nov evening: avatars in scenes and nested prefabs (PrefabGraph): the model's prefab made from the .fbx, overrides applied, stripped stand-ins resolved; a package with several avatars (PC / Quest) asks which. Unity's model-prefab GameObject/component fileIDs are NOT xxHash64("Type:X->name0") (only meshes are; tried paths, FBX UIDs, md4/md5/spooky/xxh3): overrides and objects added onto a model's bones (other than its root: GO 919132149155446097, TF -8679921383154817045, Animator 5866666021909216657) aren't matched. Hidden parts let out the body's "<OUTFIT> <piece> ON" tuck shapes. A missing material takes the picture its mesh's other materials use when it's the same size.
- Packages laid out as AssetRipper exports (Mesh/, Texture2D/, AnimationClip/ folders, meshes as .asset, path_0x... clip paths) are avatars extracted from VRChat's cache: not supported.
- 15 Nov: THE material bug: FBX UV v runs up, glTF's down; fbxblob wrote FBX's as is, so every import had its textures upside down on the layout (Ankha's hair took the body's yellow). Fixed (1 - v). Probe (fileids.yml, results on branch probe-results): Unity 6000.3 model prefab IDs for ufbx test models — Mesh = xxHash64("Type:Mesh->name0") confirmed; GameObject/Transform/renderer IDs fit none of: xxh64/xxh3/md4/md5/sha/spooky/murmur of type+name/path (any root prefix/separator), FBX UIDs, parent-ID chaining. A model with one top node: Unity makes it the root.
- 15 Nov: .blend import on the phone (BlendFile: DNA-driven reader, 2.6x-5.x, 4/8-byte pointers, gzip/zstd via Plugins/iOS/blendzstd.c + zstd's single-file decoder; Blender 5 "large BHead" files use made-up addresses unique only within an ID's data: looked up per owning ID block). BlendModel: meshes (5.x attribute storage / CustomData / MPoly-MLoop), UVs, vertex groups -> deform bones (BONE_NO_DEFORM = 1<<12), shape keys, Principled base colour texture (packed or found by name), Rigify DEF- bones re-parented through their ORG- twins / head-on-tail. Tested on generated 5.3 files (bpy 5.3 in a venv) incl. a Rigify human, and assimp's 2.69-2.79 samples (2.4x / 2.5x tessface-only files not read).

## .blend fixes (Phoenix, Hexra) + textures .zip
- DNA padding is counted from the DNA1 block's start, not the file's (Phoenix's DNA1 sat at an odd offset: "byteCount" crash).
- ListBase walk: a typed item whose Link is inside an embedded struct (ModifierData) - next = first pointer of the item. Before, only the first modifier was ever read.
- Mask modifiers (vertex-group mode, on in the viewport) applied: faces with a hidden vertex dropped. Edge-only meshes and pose bones' custom shapes (Auto-Rig Pro cs_*) skipped.
- Bone re-parenting order: own kept parent > head on a kept tail > walk up (ORG- / Auto-Rig Pro c_ twins) > constraint subtargets (Child Of head.x) > head on a kept head holding more children (ARP spine_01.x on root.x).
- Rigs.cs: ".x" is noise; "*twist"/"*stretch" sided halves read as the bone; no neck/head by name -> the spine bones above the shoulders' parent (Rigify DEF-spine.004..006).
- Materials: toon node set-ups (no Principled) - the picture scored by its name (_D, albedo vs _N, mask, ramp...) and where it goes (normal map, separate, ramp factor: data); a colour ramp driven by a data picture gives its mean colour; mix factors aren't followed.
- Picker: several files at once; .zips unpacked each into its own folder (nested .zips too); a .zip with no .blend kept as textures for the next model.

## GTA IV motorbike (stage 1)
- Your files: handling.dat from common.rpf (rpf key found by trial from default.xex), bikes' .xft/.xtd + vehshare.xtd
  from xbox360/models/cdimages/vehicles.img (IMG key = xbox360.rpf's). Bikes: pcj nrg900 sanchez faggio hellfury bobber
  zombieb; anim dicts veh@bike_spt/dirt/scooter/chopper (sit_drive, steer_l/r, steer_fwd/bwd, still, reverse, get_in_ds...).
- native/bike: tex.rs (Xbox fetch constant at header+0x1C: d0 bit31 tiled, pitch bits 22..30 *32; d1 &0x3F format
  18 DXT1 / 20 DXT5 / 6 ARGB, endian (d1>>6)&3, base d1&~0xFFF; d2 size-1; XGAddress2DTiledOffset in blocks), glb.rs
  (bones -> nodes, rigid meshes split by blend index into bone space, fragment children (wheels) in their bone's space,
  GTA (x,y,z) -> glTF (-x,z,y) -> Unity (x,z,y)), sim.rs (Transmission::process, Spring/force, tyre_force verbatim;
  balance: roll purely by a PD to atan(v*yaw/g)*(1+DesLean) - steer*StickLean, k 160 c 24 (gravity m g h / I ~ 45);
  wheel forces' roll torque removed; COM shift LeanFwd/BakCOM; wheelie/stoppie limits; InAirSteer; BrakeStabil yaw damp;
  drag a = drag * v^2), game.rs, lib.rs (db_* C API).
- Headless test (bike/examples/ride.rs, flat plane): settles at x=rest, 0-60 km/h ~3 s, 5 gears, ~126 km/h, lean held
  at 40 deg, wheelie ~55 deg, brakes, reverse when braking at a stop.
- anim: da_pose_seat (pose about the clip's root = the seat, mover added, not re-grounded).
- Bike.cs: spawn (top bar), Ride / Off / E, Gas = Jump's place, Brake = Sprint's, stick steer + lean; rays per wheel;
  push-out of what it hits, > 7 m/s into it or a spill -> rider on Delirium (Knock with the bike's speed), bike on a
  Unity Rigidbody; registered with Delirium as a Car mover. Get-on/off are 0.35 s blends (the clips not used yet).

## Bike stage 2 (user's 7 points)
- NaN: tyre_force divides by the load; a wheel just touching (a step's edge, spawning) had load 0 -> NaN pose ->
  Unity's physics broken for everything (collision gone, teleports, Reset useless). Now the game's own rule (no tyre
  below m g kv51), the step rolled back if anything goes non-finite, and Unity never takes a non-finite pose.
- Stairs launched it (ray on the next step: a huge bump-stop kick): past the travel it's a contact now (lifted out,
  inward speed removed), spring rate clamped to 3 m/s. Box push-outs with an upward normal are ground (no crash, no
  state reset: db_nudge moves pos/vel only).
- Load time: the archive key from the clips' opening (delirium_anim::KEY) - no second default.xex unpack; textures
  decoded only when a mesh uses them (vehshare.xtd has dozens); PNG deflate level 1. Open 4 ms, build ~45 ms on a PC.
- Riding controls: arrows (left/right) on the left, Gas / Brake / lean up / lean down on the right, Off top right; no
  stick. The gun hidden while riding.

## Bike stage 3
- "Knocked" + teleport on Off / crash: Delirium's Car mover puts anyone in its box (moving > 2 m/s) into NM - the rider
  too. The hero's body is now the bike's child while riding (Cars() skips who.IsChildOf(car)); Unseat() on every way off.
- Steering: arrows eased (2.5/s in, 5/s back), lock capped at atan(wheelbase * 0.7 g traction_max / v^2) - within grip,
  no sliding round when going left then right; lean target from the turn only.
- Wheels: a sphere cast (0.7 r) per wheel, the contact at the ball's bottom, edge normals leaned toward up: rolls over
  step edges instead of popping.
- Arrow icons: one texture a direction (GUIUtility.RotateAroundPivot misplaces under the scaled GUI matrix).
- Video (crash into a raised bed at 68 km/h): the ball wheel climbed the 0.6 m wall; ground hits higher than 0.85 r
  above the wheel's lowest point are skipped now (the body's box meets them). The rider flew back with the bike: the
  crash used the speed after the push-out; now velIn * 0.85 + up (over the bars), the bike tumbles nose-down.
- Video 2 (crash into the well at 50 km/h): the rider hung upright in the air beside it. Delirium's bridge Cars()
  returned at once when no car was left, so the worlds kept the last box set (the bike's, where it crashed): an
  invisible box. Cars() now clears the worlds' boxes (nm_world_set_boxes count 0) when the last car goes; the bike is
  unregistered before the rider is ragdolled.
- Video 3 (into the platform at 50 km/h): thrown ~30 m, upright in mid-air. The wreck (a dynamic Rigidbody) became a
  Delirium Object mover at once (MoversNear: loose bodies within 5 m), its box round his legs: NM shoved them out.
  Bridge: NotMovers (a set MoversNear skips); the wreck is in it 1.5 s after a crash. Throw: velIn*0.7 + up 1.5-3.5.
- Video 4: floating ragdoll by the bike lane after a crash; on the bridge, clinging outside the parapet; lying on the
  sea. A new ragdoll reads the level once (static colliders within R, non-kinematic bodies skipped): the bike's
  BoxCollider was still static at the crash (BikeFall came after Knock) and a parked bike was static too, so a copy
  stayed in the world where it was. Bridge: DeliriumRagdolls.SandboxNotLevel (never read as level; the bike's root,
  always); the crash makes the bike a loose body before the rider's ragdoll. The sea: maps' meshes all get colliders,
  water too: solid for ragdolls (left as is: passable water needs swimming or a respawn; asked the user).
- Still floating after a crash (the user: like the old fall-from-height bug). Same cause: Ground() is a ray down from
  the hips; thrown off a bike it hit the bike's box (the seat's height), the agent made at max(that, lowest bone) =
  half a metre above his feet's real ground. Ground() / GroundCollider() skip SandboxNotLevel (and triggers).

## Whole level in Delirium; faster start
- The user: make the ragdolls' collision the map itself (like SA), not reads round each ragdoll. Bridge:
  SandboxWholeLevel(level, floorY): the level's colliders gathered on the main thread (mesh caches, box corners,
  terrain at 2 m), one NM world a ragdoll size built on a ThreadPool thread (triangles split to kPiece, NM axes and
  winding as Level's Tri, the floor under it all as 4 m pieces 60 m past the map - nm add_floor asserts on its size),
  flushed to nm_world_add_mesh in 300k-triangle batches. Dolls of a size whose world is ready go in it (refcounted,
  no Level / Floor / SandboxFollow); before that, the old way. A new level (map, sandbox, ice) retires the worlds:
  freed with their last ragdoll. Called from BuildLevel, PlaceOnMap and the ice switch. NM's collision is a 2D cell
  grid (collision.rs): a whole map in one world only costs memory and the build.
- Start: da_open unpacked default.xex (LZX) and found the archive key by trial (an AES key schedule every 4 bytes
  of the program), then read all of xbox360.rpf for player.xft's skeleton - every start. Now
  <game>/delirium-anim.cache ("DAC1": xex size + mtime, the key, kv::export, the skeleton): the next start reads
  those and only anim.img's table. kv::export / import added to delirium-data. Round trip tested; not run on the
  real files (not here).

## Ragdoll off the bike: invisible steps, hovering, sinking (2026-11-16)
- The video: thrown off at ~50 km/h he went waist-deep into the red path at once, slid along it so, then lay hovering
  by the kerb. The whole-level world changed nothing because both ways of giving the level to NM cut big triangles the
  same broken way: each triangle quartered by its own width (Split / SplitNear), so a cut road triangle met an uncut
  or less-cut neighbour with corners in the middle of its edges (T-junctions). NM (collision.rs tuples) finds a
  triangle's neighbours by shared corners; an edge without one is an outside edge, whose contacts aren't filtered by
  the neighbour's normal (ragdoll.rs world_meet across_ok): sideways pushes all along the cut lines.
- Now Conform (DeliriumRagdolls.cs): an edge is halved iff it is longer than kPiece (x/z) on its own, at its exact
  middle (commutative sums: bit-identical from both sides); 1, 2 or 3 edges cut -> 2, 3 or 4 pieces, recursively.
  Test (scratchpad conf/t.cs, 200 random 5x5 grids of 0.5-40 m quads): every inner edge in exactly two pieces, the
  outer ones once, widest piece 4.0 m. Level's SplitNear prunes pieces out of reach but cuts the same.
- Bike.cs LiftOutOfGround: before the rider is ragdolled, the body lifted by its deepest bone's depth under the
  ground under it (+0.1 m): a leg started under a one-sided surface stays under it.
- Still the same on the phone (16 Nov, 14:18). Looked for why NM's ground could be wrong where the map's isn't:
  - NM resolves a limb sunk into a triangle along the triangle's face and edge normals only (gjk.rs Pen::Tri): a
    triangle facing down pushes it further down. The map's materials are often glTF doubleSided (drawn Cull Off), so
    a road made facing down looks right and was given to NM facing down. A mirrored node (negative scale) turns every
    face of its mesh round in world space too. Cached now orients (Facing): mirrored -> all turned; two-sided
    material -> faces pointing more than 60 degrees down turned up (walls left as made). Boxes in a mirrored space too.
  - SizeKey rounded the ragdoll's size to 0.05: a world built for 1.0 served a ragdoll of 1.02 (2% off, metres far
    from the origin). Now the exact size.
  - Menu > Physics view: NM's ground under a grid of rays round each ragdoll (green up / red down / yellow wall, drawn
    through everything) and its parts (blue, pink touching). New nm_world_raycast_face (the triangle's own face).
- The user: "a plain ragdoll is fine, only off the bike". The cause, at last: rig.rs make ties each bone to its NM
  part by their places in two poses, the rest (bind pose with its hips on the hips now) and the agent as made
  (nm_agent_create: standing, its lowest part's bottom at `pos`). The Doll made the agent at the lowest bone now
  (feetNow). Standing, that is where the bind pose's feet are; seated on the bike the feet are on the pegs ~0.5 m
  under the hips, not a leg's length: every tie got that gap, NM's body ~0.5 m over the drawn one for the whole
  ragdoll: the drawn body sank into the path (waist-deep), and stopped short of walls NM's body met. Now the agent is
  made at the bind pose's own lowest bone (At(b)), whatever pose he's in.

## GTA IV's sounds; bike handling; buttons; the thrown rider's legs (2026-11-16)
- The Xbox audio: audio.rpf (RPF2: config/sounds.dat15, game.dat16, curves...), xbox360/audio/sfx/*.rpf (RPF3, names
  hashed: <joaat(rpf)>/<joaat(bank)>; resident.rpf's 19 banks = joaat of AMB_RESIDENT, COLLISIONS, DOORS,
  ENGINE_RESIDENT, EXPLOSIONS, EXTRAS, FEET_RESIDENT, FRONTEND_GAME/MENU, HELICOPTER, HORNS, MELEE, RAIN,
  SCANNER_RESIDENT, SPEECH_RELATED, TRAIN, WATER, WEAPONS, WHEEL_LOOPS; waveslots.xml lists them). The RPF3s take
  audio.rpf's key (find_by_trial only knows RPF2's root).
- A bank (big-endian): u64 table, u64 ?, u32 count, u32 0, u32 data base; table entries {u64 info offset, u32 wave
  hash, u32 info size}; info {u64 data offset, u32 hash, u32 bytes, u32 samples, i32 loop start (-1 once), u16 rate,
  i16 headroom, then XMA: 0, 0, 56, loop bits.., packets, 0, seek table; or one word: 16-bit BE PCM}. XMA2 in
  2048-byte packets: ffmpeg's xma2 decodes them given XMA2WAVEFORMATEX extradata (34 bytes); counts exact.
- sounds.dat15 (Metadata, v15): 18470 objects with names; type byte, u32, u32 2-bit flags, u32, u16 field mask (bit0
  volume s16 in 1/100 dB, bit2 pitch s16 cents), ... Children by joaat(name), a wave by its hash. Types: 12 simple,
  13 multitrack, 14 randomized, 11 stereo pair, 10 crossfade (first = near), 6 wrapper, 2 envelope, 7 sequential...
  game.dat16 (v16, 2129 objects): W_GLOCK/W_UZI/W_AK47/W_PUMPSHOT/W_SHOTGUN/W_RIFLE (fire @10), PCJ/NRG900/SANCHEZ/
  FAGGIO/BOBBER... (@18 engine low, 22 high, 26/30 exhaust, 34 revs off, 146/150 idle, 206 start, 298 land, 310
  ignition), MELEE_COMBAT_JAB (@14 knuckle, 18 fist), FOOTSTEPS_CONCRETE_CLEAN (@32 LT heel, 40 scuff, 48 land).
- native/sound (delirium-sound, ds_* FFI); ci/xma.c + ci/ffmpeg-ios.sh: FFmpeg n7.1 with only the XMA decoders,
  built on the macOS runner (cached), merged into libdelirium_ios.a before xcodebuild. Checked here: the ffmpeg CLI
  standing in for the decoder (sound/examples/play.rs): 59 waves of 7 sounds decoded, sane levels and shapes.
- Phone files: audio.rpf next to default.xex; xbox360/audio/sfx/resident.rpf, streamed_vehicles.rpf (bike engines).
- Bike: turning at 100 km/h 13 -> 26 deg/s (grip limit 0.7 -> 1.0 g, bars 2.5 -> 4/s), a yaw toward the bars'
  bicycle rate and the sideways speed damped (sim.rs), the rear's spin taking gas off; ground normals eased (a seam's
  kick). Buttons: lean up/down up the right edge over Gas. Thrown rider: the plain knock (no high fall's pedalling).
- (17:17) Ragdoll sounds: a hit in mid-air, staggering heard as hits, too many while rolling. nm_agent_get_part_contact's
  flags count a part touching its own body (ragdoll.rs: self touches |= kv95); new nm_agent_get_part_ground = the
  game's `collided` (touch & kv95 == kv7: the world). Sounds.cs Contacts: per part, a foot coming down while upright
  (balancing / a stance) is a step; any other part that was off the world 0.2 s landing at > 2.2 m/s a hit; a step
  per 0.16 s, a hit per 0.25 s, loudness by the part's speed (DollState.PartSpeed).
- A long fall landed on its feet every time: highFall's pdStrength torque turns the pelvis to land feet first
  (nmhf.rs). Game.Tumble: "highFall start=true pdStrength=0 orientateBodyToFallDirection=false" and a starting spin
  (Doll.Spin: each part's mass times w x r about the centre of mass), 1.5-4.5 rad/s, mostly a somersault.
- (17:44) Health from the world's hits: Game.Impacts, a ragdoll's centre losing > 7 m/s in a frame while touching the
  world: (lost - 7)^1.4 * 12 + 4 off 200 (3 m drop starts hurting, 10 m about all, more kills). Hero's bar under his
  status (HeroGui HealthBar); Menu > Automatic > "Hero can't die" (heroImmortal; "Unlimited health" stays for all).
  Any death (hits, fire, a head shot, the Kill tool): DeliriumRagdolls.Die = dead + stopAllBehaviours + relax at
  stiffness 0 (relaxation 100: only joint limits), once (Man.Limp), till Reset.

## GTA V's movement from Grand Theft Gmod (2026-11-16, evening)
- D:\grandtheftgmod_0899: the addon after its exporter ran on the user's GTA V (clip data: `from = "move_m@generic.ycd"`,
  `exporterVersion = 3`). models/grandtheftgmod/anims/{male,female}_*.mdl (Source MDL v48, 65 bones: SKEL_ROOT at the
  hips, ValveBiped.Bip01_* with Spine..Spine2, Spine4, Neck1, Head1; inches, X forward Z up; all animations inline,
  long ones in 30-frame sections, no movement: in place), lua/grandtheftgmod/clips/lib_male_move*.lua (each clip's
  seq, dur, frames, move, speed in inches/s, a root-motion curve, foot/MoveEvent tags), sh_motion/sh_loco (the
  addon's GTA V locomotion: states IDLE/START/MOVE/STOP/TURN/AIR/LAND..., MoveBlend by mbr, gait, dir, slope).
- native/anim/src/mdl.rs: studiohdr bones (216 B), animdescs (100 B), seqdescs (212 B); mstudioanim_t lists: raw
  Quaternion48/64, Vector48 (half floats), or RLE euler/position tracks (ExtractAnimValue), sections (the last frame
  of a sectioned anim in a section of its own). Checked by plotting walk/run/sprint/idle: right.
- The anim library's second set (STATE_V, clip numbers from 1<<20; dv_open, dv_clip; da_clip_info/sync/pose take
  either): the Source skeleton as GTA IV's names (key(): valvebipedbip01 prefix, spine4->spine3, neck1->neck,
  head1->head), the clips' speeds from the lua (walk 1.74, run 4.74, sprint 7.06 m/s), sync from the way it faces.
  Onto the mannequin (examples/v.rs): stands at 0.97 m, feet on the ground, facing +X, walk/run plotted right.
- GtaAnim.LoadV after GTA IV's clips: Move[0..3] = gtgl_male_move_idle/walk/run/sprint, Jump[1] = fall_med, and a
  jump's take-off held by jump_launch_l (Hero PickClip, heroJumped). Next: starts/stops/turns from the clip data.
- Phone: male_move.mdl and lib_male_move*.lua beside default.xex (or the addon's folder as grandtheftgmod_0899).
- (19:50) GTA V's starts, stops, 180s and its own footsteps. The clip data parsed in full (lua_meta -> Meta: speed,
  dur, curve as x fwd / y left m / turn left deg samples evenly over the clip, heel marks L/R, the blend_out_*
  MoveEvent), dv_clip_data. Hero.VAct: from standing the stick's way picks wstart/rstart {l_0, l_m90, l_m180, r_0,
  r_90, r_180} (its turn bent to the exact angle over the clip), letting go wstop_{l,r}_0 / rstop_{l,r} (the foot
  after the last heel down), pulling back at a run run_turn_180_{l,r}; the clip moves him (its curve through the
  usual capsule slide) to its blend-out mark, then the walk/run loop starts on the same foot (the last heel mark,
  the loop's own heel mark for that side). Footsteps on GTA V clips' heel marks, not at phase 0 / 0.5.
- (21:15) Controls as GTA V's: the stick walks (lighter push slower), Sprint held jogs (the run), Sprint tapped
  sprints (each tap +0.4 to sprintPower, running down 0.55/s; sprint over 0.5, kept down to 0.2). Smoother: speed
  and heading apart (speed eased 4.5/3.2/2.4 m/s2 up by gait, 4-6 down; heading turning 480 deg/s at a walk down to
  150 at a sprint), the facing smoothed (SmoothDampAngle 0.12 s), GTA V's gaits blended by speed (Gait: walk/run/
  sprint pairs, one stride), clip cross-fades 0.3 s.
- (22:18) Shaking when turning hard at a jog: the run 180 was measured from the velocity but turned from the facing,
  so it could end still > 150 deg off and start again (turn after turn). Now from the facing (both > 150), and 0.35 s
  between two actions. Smoother: heading and speed on damped springs (SmoothDampAngle 0.12-0.3 s by speed, max
  520-200 deg/s; SmoothDamp speed 0.28/0.38/0.55 s up by gait, 0.22-0.35 down), facing 0.09 s. Landings: after
  > 0.3 s in the air, GTA V's jump_land_{l,r} running on (act kind 4: its curve, or on at the landing speed) or
  land_stop_{l,r} when stopped, then the loop on the same foot.
- (23:40) GTA V's climbs and vaults, aims and shots. The anim library: the addon's male_guns.mdl read beside
  male_move.mdl (Anim.extra; its tracks put on the first model's bones by name), lib_male_guns*.lua parsed too,
  zcurve (a climb's root height, inches -> m) as dv_clip_data what=2, pose mode 3 / da_pose_ground (the clip about
  the model's ground: no re-grounding, no centring; a climb's last frame then matches its exit's first exactly), a
  strafe's sync from its own way (curve). GtaAnim.Motion/Rise sample the clip data as the addon does (a sample every
  third frame). HeroClimb.cs: Jump in front of a ledge 0.48-2.95 m up runs Grand Theft Gmod's FindLedge (probes at
  0.5/0.91/1.37 m, range 0.61 or 1.12 m by speed, face within 50 deg, the top from above, depth to 1.02 m with a
  drop > 0.46 m: a vault, head room, room at the end) and pick_climb (low: standclimbup_20/80_low or close, at a run
  run_climbup_20/80_{l,r}[_close], vaults standvault_20/80; high: standclimbup_/runclimbup_ bands 80/140_low,
  140_high/180_low, 180_high/220, 220_high/295_low blended by height, the pair whose reach fits best). The climb:
  its curve plus the shift to the wall (smoothed over 30%), its zcurve scaled to the real height, the facing turned
  onto the wall; then clamberpose_stand/walk/run (room 1.0/2.0 m) or standclimbup_exit[_walk] / run_climbup_exit_*
  as act kind 5, or after a vault standvault_exit / run_vault_exit_* / clamberpose_fall* down the far side (its own
  drop, the vaulted top not ground). Aiming: GTA V's strafes (mstrafe_{walk,run}_* 8 ways, mstrafe_idle) for the legs,
  the gun's aim_{high,med,low}_loop blended by the camera's pitch (47 up / 66 down) on the upper body, the raise
  (idle_2_aim_fwd_*) when he starts, each shot its fire_* clip (an automatic's looping while held) plus a kick on a
  spring (pistol 7 deg ... sniper 15). Guns: pistol wpi, deagle wp5, SMG wsm, AK war, shotgun wpu, sniper wsr.
- Phone: male_guns.mdl beside male_move.mdl, and lib_male_guns*.lua beside lib_male_move*.lua.
- (23:27 user) Bugs: no steering in a landing or a start; falling through what he climbed or jumped against; turned
  away from walls (couldn't face one to climb); turning not GTA V-like; wants GTA V's camera. Fixes:
  VAct moves him by the clip's step each frame (not to an absolute track), turned by actOff, which the stick bends
  toward its way (starts, landings, run turns, climb exits that walk/run on; a start pushed > 110 deg back is let
  go). Heading = intent (velocity before the wall slide: heroIntent / heroVelSlid), facing = heading (0.05 s), the
  heading turning at a capped, eased rate (560 deg/s at a walk .. 230 at a sprint, accel-limited), speed off on hard
  turns (to 60% at 160 deg), a lean into turns about his feet (0.3 x the physical lean, max 12 deg). Ground: a 0.2 m
  sphere instead of a ray (a climb ends with his middle a few cm short of the edge: the ray missed the top and he
  dropped), the wall capsule down to 0.3 m in the air (his feet went into a box's top over its edge). Climb probes
  the stick's way. Camera: eased distance/side/height (aim 1.75 m over the shoulder, 3.3-4.1 m by speed), lagged
  pivot (more vertically), recentres behind him while running after 1.2 s untouched, sphere-cast pull-in at once and
  slow let-out, FOV +6 at a sprint, -6 aiming.
- (00:29 user, video) Still walks through the wall at the top of the stairs (Minecraft map) and falls out of the
  world. Cause: Physics casts ignore a collider they start touching, and the map is a few big MeshColliders: on
  the stairs his capsule touched the next step, so the whole map was missed (walls too), and the ground sphere,
  starting inside, missed the ground. Now a CharacterController ("Hero mover", Ignore Raycast layer, in
  SandboxNotLevel so Delirium's world skips it; r 0.25, h 1.7, step 0.5, slope 55): Move each frame (-0.04 down on
  the ground, a 0.55 m step-down probe), teleported (disable/enable) when heroPos is set elsewhere (climbs, resets),
  off while ragdolled / riding / noclip. The vault's drop stays kinematic. The body is drawn on a smoothed height on
  the ground (the controller steps up at once).
- (00:48 user) After climbing something small with a drop behind, the fall clip, a moment's freeze, then a ragdoll.
  The high fall was by speed (vy < -8.5): a vault's kinematic drop ended fast (run_vault_exit drops 3.6 m, its last
  samples ~8 m/s), and any 2.6 m drop did it; the freeze was the switch to Delirium. Now by height fallen (> 4.5 m
  from the top of the fall, heroFallFrom) and the vault's drop handed on at most 5 m/s.
- (02:39 user) Garry's Mod maps in the sandbox (no prop spawn menu). D:\Steam\steamapps\common\GarrysMod: maps
  gm_construct / gm_flatgrass (v20), content in sourceengine/*.vpk (CS:S, HL2) and garrysmod_*.vpk.
  Stage 1 (native/bsp, delirium-bsp in libdelirium_ios.a): the .bsp read (lumps: entities, planes, texdata +
  string table, vertices, nodes, texinfo, faces, leaves (32/56 B by lump version), edges, surfedges, models,
  dispinfo/dispverts), the world and brush entities (not triggers, areaportals, occluders, clips, env_*, rendermode
  10) at their origins, faces without sky/trigger/nodraw/hint/skip flags or tools/ materials (toolsblack kept),
  displacements as (2^p+1)^2 grids from the corner nearest startPosition (row c0->c1, column left->right), the 3D
  skybox left out (sky_camera's leaf's area: its leaves' box), triangles turned to face the plane's normal (glTF
  CCW). Written as a .glb (Source inches -> m, (x, z, -y)): a mesh per material, its reflectivity as the colour,
  UVs in 0..1 by the texture's size, water BLEND + "[nocollide]", glass see-through, a Spawn node at
  info_player_start. gm_construct: 29k triangles, 184 materials, 492 skybox faces out; renders right (pond, hills).
  Sandbox: .bsp in the files list (Map only), converted on use (dbsp_convert -> temporaryCachePath), a "GMod map
  (.bsp)..." button (the same picker, now taking .bsp), no colliders on [nocollide] meshes.
- Stage 2, textures: vpk.rs (v1/v2 dir trees, archives beside, preload bytes), content.rs (the pakfile zip:
  stored/deflate; packs: garrysmod first, then hl2, then the rest; loose folders with "materials"; VMT KeyValues:
  $basetexture, $translucent, $alphatest, "patch" includes; PNG writer: Sub filter, zlib level 3), vtf.rs (7.0-7.5,
  resources in 7.3+, the largest mip <= 512, DXT1/3/5 and 8-bit formats to RGBA). A picture once in the .glb however
  many materials (cubemap patches) use it. gm_construct with garrysmod + hl2_misc + hl2_textures: 181 of 184
  materials textured (glass and water's beneath have none), 16.5 MB, 0.75 s here; renders right. On the phone the
  .glb is cached (temporaryCachePath, keyed by the map's size/time and the packs in mods) and its line kept.
  Packs looked for under Documents/mods (any depth to 4), the map's folder and Documents.
- (03:11 user) GMA. gma.rs: GMAD v1-3 (required content list in v>1, name, description, author, version, the file
  table {index, path, i64 size, crc} till index 0, then the bytes), LZMA "alone" Workshop downloads unpacked
  (lzma-rs). A .gma's first maps/*.bsp converted, the addon's own files searched for textures (after the pakfile).
  Compressed BSP lumps ("LZMA" id, size, packed size, 5 properties) and zip LZMA entries (method 14) read too.
  User's samples: gm_stairs (The Ultimate Ragdoll Testing Map, plain .gma) and gm_falleritus8_2008 (an LZMA Workshop
  cache file): both convert and render right. Sandbox: .gma listed as a GMod map, the picker takes .gma.
- (10:40 user, screenshot of a voxel race map) GMod maps look flat/white, parts and textures missing. Causes: no
  baked light (Source maps are lit by their lightmaps), no material tint ($color: one white texture tinted per
  material on such maps), no static props (trees, flags, lights: the next stage). Done: lightmaps (lump 8, or HDR 53
  when that's all: ColorRGBExp32 -> gamma, half brightness), every face's (style 0; a bumped face's first of four)
  shelf-packed 2048 wide (to 4096 high) with a 1-texel border, faces without one on a grey (= white doubled) block;
  TEXCOORD_1 from the lightmap vectors (clamped inside the face's rect), the picture in the .glb and every material's
  extras.lightmap; GlbScene reads TEXCOORD_1 into uv2 and sets _LightMap/_LightMapOn; Delirium/Lit: emission =
  albedo x lightmap x 2 x 0.85, albedo x 0.2 for the sun and shadows. $color / $color2 ("[r g b]" or "{255 ...}") as
  the baseColorFactor. Checked: gm_stairs' lightmap (2048x511) renders with its baked shadow in place;
  gm_falleritus8 has none (a fullbright map).
- (10:47 user) An addon with several maps ([DESTRUCTION UPDATE] Natural Disaster Survival: 3 maps, 441 materials,
  180 MB): choose among them. gma.rs reads just an uncompressed addon's header and table (files read from it on
  demand, never all in memory); convert takes "x.gma#maps/y.bsp"; dgma_maps lists an addon's maps. Sandbox: each
  map of a multi-map addon is its own entry ("addon.gma › gm_y"), cached per map; removing one removes the addon.
  gm_natural_disaster_survival: 108k triangles, 193/193 materials textured from the addon itself, lightmap; renders
  in colour (red/white barriers, orange and blue buildings, trees are brushes here).
- (11:22 user) gm_nocheese.gma: "No meshes in the file". The map is all models (51 static props, every brush face
  a tool face). Stage 3, models: studio.rs reads a .mdl (v44-49: textures + material folders, skin families, body
  parts -> first model -> meshes), its .vvd (LOD 0 through the fixups) and .vtx (v7; LOD 0; strip groups 25 or 33
  bytes, by which fits; trilists) into triangles with their materials. bsp.rs: the game lump's static props
  ("sprp", flags bit 1 LZMA; v4-11 by their stride; origin, angles, model, skin, solid, v11 scale) and prop_*
  entities with a model; placed with Source's AngleMatrix, oriented by their vertex normals, smooth normals kept,
  non-solid ones "[nocollide]" (batch key flag 1<<24), lit by a block of the map's average luxel (x1.3, at most
  150) when the map has a lightmap. Model materials have 1x1 "size" (their UVs are already 0-1). gm_nocheese: 51
  placed, 78.6k triangles, 62/62 textured; renders right (Bikini Bottom, Krusty Krab). gm_stairs / falleritus
  name HL2/CS:S models (props_c17, de_inferno): found once those packs are in mods/gmod.
- (12:11 user, gm_scrapland) Each map's own skybox and look. sky.rs: worldspawn "skyname" -> skybox/<name>{rt,ft,lf,
  bk,up,dn} (VMT $basetexture or the .vtf), into a 2048x1024 equirectangular panorama in Source's directions. Face
  layout from HL2's sky_day01_01 itself (seams 0.3-1 of 255 apart against 7-106 otherwise): Quake 2's st_to_vec but
  lf = -X, bk = +Y (rt +X, ft -Y); sides half as tall as wide are their upper half, below the horizon the sides'
  last rows' average (and for a placeholder dn). env_fog_controller (fogenable: colour, start, end, max density),
  light_environment ("pitch" negative-down or the angles' pitch, yaw; _light colour and brightness/350; _ambient)
  into "<glb>.env" with "sky=<glb>.sky.png". Water: its $fogcolor as its colour. Sandbox: MapLook.cs applies the
  .env after a GMod map loads (Delirium/Sky panorama skybox from Resources, linear fog scaled with the map, far
  clip to the fog's end within 300..3000 m, sun colour/intensity/direction, trilight ambient) and puts the
  sandbox's own back for any other map. The lightmap texture is kept out of the pixel-art filter.
- D:\gm_scrapland.gma is over the 400 MB staging limit: the user tests it on the phone (or extracts its .bsp with
  gmad for me).
- (12:50 user) FPS drops a little on GMod maps; changing maps many times crashes (memory). Leak: a map's meshes,
  textures and materials (made at run time) were never destroyed with its objects, and Delirium's mesh cache held
  them too. ClearLevel now destroys the map's Owned objects, clears Delirium's mesh cache (SandboxForget), and calls
  Resources.UnloadUnusedAssets + GC.Collect (the static-batched meshes); a replaced character template unloads
  likewise. GMod maps' textures are compressed as they load (Texture2D.Compress: ETC2 on the phone, a quarter to an
  eighth of RGBA32; the lightmap left as is), and a lightmapped GMod map casts no sun shadows (it has its own baked).
- (13:01 user) "Some maps have a model only from one side"; a dusk map is black in the sandbox but lit in GMod.
  3D skybox: its faces and models (inside the sky_camera's area) now drawn round the map at the camera's scale
  ((p - sky_camera) x scale, "scale" or 16), not stood on, lightmapped; gm_construct gets its ring of hills and its
  mast back. The floating building bits were 3D-skybox props placed raw. Exposure: the baked light's average (every
  5th luxel's luminance) brought up to 0.22 (x1-6, never darker), as GMod's HDR eye does; the sun and ambient follow
  (ambient at least 0.45). $nocull materials double-sided. (Faces a map's builder never made, the backs of facades
  you can't reach, stay missing: GMod draws nothing there either.)

## GMod maps: gm_bigcity_dusk fixes, map-change memory (2026-11-17)
- HDR-only maps (no LDR lightmap, lump 8 empty): lightmap offsets come from the HDR faces lump (58), not lump 7.
  Before, bigcity_dusk's faces read luxels from the wrong places (wrong, patchy light).
- Exposure clamp raised 6 -> 12 (bigcity_dusk: mean luxel 0.019, now x11.4).
- Lightmap atlas packed tallest-first (2048x3380 -> 2048x1014 for bigcity_dusk; fewer faces lost to the 4096 cap).
- Scale bug: the 3D skybox (drawn x16 round the town) made MapBounds > 4000 m, so SetMap shrank the map x0.01.
  GMod maps are already in metres: no auto-shrink for them; MapBounds ignores [nocollide] (sky, water).
- Memory: the pakfile is indexed, entries unpacked on demand (not all at once); the .gma's map not copied twice.
  Native peak for bigcity_dusk 328 -> 210 MB.
- Map change: the old map is freed with DestroyImmediate (objects, owned meshes/textures/materials, static-batch
  meshes) BEFORE converting/loading the next. Before, Destroy was deferred and UnloadUnusedAssets async, so both
  maps were in memory at once. A failed load falls back to the default map.
- Log: sandbox-log-previous.txt keeps the run before (the crash's run); map loads log memory; Application.lowMemory
  is logged and unloads unused assets.

## GMod maps: 3D skybox textured and drawn by its own camera (2026-11-17, later)
- Bug: to_glb looked textures up by the material index with NOCOLLIDE stripped, but convert stored them under the
  full key, so every [nocollide] batch (3D skybox, water, non-solid props) lost its texture (flat sun-coloured
  boxes in bigcity_dusk). Now looked up by the full key first.
- 3D skybox batches get SKY3D (1<<25): mesh name "[sky3d] [nocollide]". Unity puts them on layer 29 and a child
  camera ("3D skybox camera", depth -1, far 20000*k) draws only that layer over the 2D sky; the main camera then
  clears depth only and skips layer 29 (Source's order). Before, the main far plane (fog end, ~640 m) cut the
  skybox town (out to 1250 m in bigcity_dusk) and its buildings could cut into the map.
- .env "skyfog=": the sky_camera's fog (distances x its scale). Source's fog caps at fogmaxdensity; Unity's linear
  can't, so the sky camera gets a line through Source's curve at 30% and 100% of the skybox's farthest distance.
  SkyCamera swaps RenderSettings fog in OnPreRender/OnPostRender and turns shadows off while it draws.
- examples/finddbg.rs: material/texture lookup from a .gma's map pakfile (debugging).

## GMod maps: a third of the faces were inside out (2026-11-17, 15:20)
- User: walls of a house missing from outside, there from inside; walks through them. Cause: dface_t.side is just
  planenum & 1 (planes come in pairs, n and its flip n^1; a face's planenum is already its own facing plane).
  The converter flipped the normal again when side == 1, so every face on an odd plane (~32% in bigcity_dusk:
  9468 of 29583) was wound backwards: culled from the front, drawn from behind, and the CharacterController
  passed through it from the front. Normal now taken from planes[planenum] as is. Verified by a Workbench render
  with backface culling at bigcity_dusk's spawn: the missing building walls and curb sides are back.
- The earlier "two-sided colliders" commit (wrong diagnosis) reverted.

## GMod Workshop player models (2026-11-17, 16:10)
- native/bsp/src/player.rs: models(gma) lists an addon's player models from its Lua
  (player_manager.AddValidModel("Name", "path")), else any .mdl with a pelvis and a head that isn't a weapon,
  hands or a prop. convert("addon.gma#models/x.mdl") -> a skinned .glb: studio::Model (now with bone parents and
  poseToBone at mstudiobone_t+96), bind pose = poseToBone inverted (orthonormalized), mesh = LOD 0, first model
  of each body part, default skin; VVD's 3 weights/vertex -> JOINTS_0 (u16) / WEIGHTS_0; textures from the addon
  then the packs ($basetexture, or $iris for eyes). Axes: rows (his left, up, forward) with left = L thigh - R
  thigh levelled, so he faces glTF +Z whatever way the model was built (Prepare only turns him 180).
- FFI: dgma_models (path|name lines), dmdl_convert (dbsp_error for the line). Example: examples/pm.rs.
- Models.cs: an addon's maps AND player models are listed one entry each ("addon.gma#maps/x.bsp",
  "addon.gma#models/y.mdl"), a single-map addon too, shown by their own names ("gm_city  (temp.gma)",
  "Buddy  (player model, x.gma)"). Player models get Hero / Everyone else; cached as <addon>-<model>_*.mdl.glb.
- Verified (Kick the Buddy addon): 6055 tris, 42 bones, 3 textures; Blender: faces +Z, textured, a raised arm
  and a bent knee deform the mesh right.

## Player models: Delirium refused Kick the Buddy (2026-11-17, 16:30)
- Log: "can't ragdoll Hero: nm_build_fit: joints not finite, or a joint on its parent's". Buddy's Spine, Spine1,
  Spine2, Spine4 and Neck1 are all at one point (and each clavicle on its upper arm); nm_build_fit refuses two
  of its 21 joints closer than 1 mm. Rigs.LeaveOutStacked: a spine/neck bone within 3% of the hips-head length
  of the last kept one, a shoulder on its arm, a toe on its foot are left unmapped (renamed aux by part_for_name),
  so nm_rig_joints interpolates the spine and neck between Spine and Head and puts the clavicles 30% from the neck.
  A "Spine" on the hips is replaced by the next spine bone up that's apart.
- DeliriumRagdolls.LateUpdate: a doll whose character was destroyed this frame is skipped (it threw a
  NullReferenceException in Doll.Pose and stopped the other dolls' posing; Prune frees it next frame).

## Models browser (2026-11-17, 17:00)
- Browser.cs: a "Models" button (top bar, and in Files) opens a full-screen browser, GMod spawn-menu style: tabs
  Player models / Maps, search, a grid of pictures with their names (and Hero / Everyone / Map on the ones in
  use), the one touched on the right (a character turning in 3D, drag to turn; a map's picture), with
  Be him (hero) / Everyone else / Load map / Remove.
- Kind: .gma#*.mdl and .vrm characters, .bsp / .gma#maps maps, a .glb by its JSON ("skins": a character).
- Pictures cached in temporaryCachePath/icons/<FNV of entry|size|date>.png. Characters: loaded one at a time
  (0.25 s apart, while the Player models tab is open), Mannequin.Prepare'd, photographed on layer 30
  (PreviewLayer, at y -3000, main camera excludes it) by a disabled camera into an ARGB RenderTexture (clear
  alpha 0), fog off for the shot. Maps: the addon's maps/thumb/<map>.png (native dgma_file), a png beside a
  .bsp, else the main view (sky camera first) 0.8 s after the map first loads (MapIconLater, from UseFile).
- (17:30) The turning 3D preview on the right removed (its buttons didn't fit): name, file, in use, and the
  buttons only. Maps tab froze ~5 s: each map's thumbnail opened its addon (dgma_file; a Workshop .gma is
  LZMA-packed, unpacked whole on open). Now dgma_thumbs unpacks all of an addon's maps/thumb/*.png at once into
  icons/thumbs-<hash>/, on a Task; tiles show "no picture" until it's done, then pick it up.

## Your GMod addons' folder; addons read in the background (2026-11-17, 18:10)
- User: ModShelf downloads GMod mods (.gma) into its folder inside LiveContainer, many subfolders; moving them by
  hand is a pain. "Pick GMod folder..." (Files tab, and the browser's header): a second security-scoped folder
  bookmark (DeliriumPicker.mm: DP_PickGmodFolder / DP_RestoreGmodFolder / DP_ForgetGmodFolder, bookmarks kept per
  key); RefreshFiles adds every .gma and .bsp under it (all subfolders). Shown as "GMod folder/...", never
  removed (Remove says to do it there).
- Addons.cs: .gma listing moved off the main thread: native dgma_list (one open: "M maps/x.bsp" and
  "P models/y.mdl|Name" lines, the maps' thumbnails written on the way) on a worker thread, one addon at a time;
  results cached in temporaryCachePath/addons.txt by path|size|date (next launch: instant). Not-yet-read addons
  aren't listed; the list is rebuilt when all are done (or every 4 s while reading). dgma_maps/dgma_models no
  longer called (kept in the library).

## GMod maps' working parts (entities) (2026-11-17, 21:40)
- Converter: Map.entities_kv (all keys in order, outputs repeated), model_bounds (lump 14). Brush entities that
  move or are told to (is_mover: func_door*, func_button, func_rot_button, func_movelinear, func_tracktrain,
  func_train, func_rotating, func_brush, func_wall_toggle, func_illusionary, func_breakable, func_physbox...) and
  prop_door_rotating / named prop_dynamic get their own batches: key | ent_key(i) ((i+1)<<32; MAT_MASK 0xffffff),
  mesh "... [ent i]". Beside the glb: ".ents" (key\tvalue lines, "#mins"/"#maxs" brush box in Source units
  with origin, "--" after each; i = order) and ".sounds/<path>" (every .wav/.mp3/.ogg value found via content).
  Cache name now *_e1.bsp.glb (old ones re-converted).
- MapEnts.cs: ents read; "[ent i]" meshes grouped under "ent i ..." (pivot at origin), kinematic Rigidbody, their
  colliders not in Delirium's level, not static-batched. I/O queue (delays, times, !self/!activator/wildcards,
  AddOutput). Classes: func_door / func_water_analog / func_button / func_movelinear (move along movedir by
  |size·dir| - lip; wait; toggle; locked), func_door_rotating / prop_door_rotating / func_rot_button (axis flags,
  distance; prop doors open away from the hero), func_rotating, func_tracktrain / func_train + path_track /
  path_corner (OnPass, speed, wait), func_brush / func_wall_toggle (Enable/Disable/Toggle, StartDisabled,
  Solidity), func_illusionary (not solid), ambient_generic (PCM .wav read by hand -> AudioClip; flags 1 everywhere,
  16 start silent, 32 not looped; radius; PlaySound/StopSound/ToggleSound/Volume), logic_auto, logic_relay,
  logic_timer, logic_case (InValue, PickRandom), logic_branch, math_counter, point_teleport, trigger_once /
  multiple / teleport (to its target's place and yaw) / push / hurt (>=100 kills); Kill, FireUserN.
- The hero: a lift or train under him carries him (its matrix change applied to heroPos/yaw); "Use" button
  (yellow, beside Aim; E on a keyboard) when a usable button/door is within 1.6 m of his chest and not behind
  the camera; touch-opening doors and touch buttons on entering their box.
- Not yet: particles (info_particle_system .pcf), env_sprite glows, NPC/vehicle entities, soundscripts
  (named sounds, not files), momentary_rot_button's position, func_physbox physics.
- (22:30) gm_stairs (user's ragdoll test map): func_tanktrain (= tracktrain, added to is_mover; cache _e2) with
  invisible brushes and prop_dynamic cars / a train001 and trigger_hurt parented to it. EntsStart now parents
  first (an entity without meshes gets an empty pivot "ent i ..."), then records home pose and each box in its
  own T space (LocalBox: triggers on trains move and turn with them), then runs Setup (trains jump to their first
  path_track with their children). Tracktrains: placed at node + "height", facing the next node at once, then
  turning toward it at 120 deg/s (orientationtype 0 / flag 16: fixed); facing = R(dir) R(src +x)^-1 home.
  phys_motor: turns attach1 (a func_physbox) about the line origin->"axis" at "speed" deg/s (flag 1 on;
  TurnOn/TurnOff/SetSpeed). trigger_push speed capped at 40 m/s.
- (21:55) Trains: facing now Source's (origin -> the point "wheels" units further along the track, every step,
  set at once) instead of turning 120 deg/s toward the next node (the car swung and slid sideways round corners
  and on the turnaround). Ragdolls meet moving parts: every MeshCollider of a moving entity (kMoving classes, or
  anything with a parentname) is registered with Delirium as a mover box (RegisterMover: mesh bounds, centre in
  the piece's frame): trains (and what hangs from them) as Train (brace, knock standing people down), the rest as
  Object (func_rotating knocks down). Static brush entities (func_brush, func_wall_toggle, func_breakable...)
  are back in Delirium's level.
- (23:00) User: cars stand and drive sideways. gm_stairs: tank_a_1's track runs along y, its car (yaw 270) along
  it; Source's formula (+x forward) turns the whole train 90 degrees at the start. Now a train's "home" forward
  is its first stretch's direction (first path_track -> its target): it starts as placed, then turns with the
  track. Doors: func_door_rotating opens away from the hero only when it turns about up and isn't "one way"
  (flag 16; before: only WHEN 16 was set); prop_door_rotating opendir 2 / spawnpos 2 open the other way.

## Quest 2 (VR) build, stage 1 (2026-11-19)
- User wants a Quest 2 VR version: first person with BONELAB-like hands that collide with the world and the NPCs,
  smooth locomotion (left stick), and a "Drunk" button: the hero goes ragdoll and you steer him from third person.
- Build: .github/workflows/quest.yml (all Linux). native/android (cdylib "delirium" = libdelirium.so: same crates as
  ios; delirium_set_home sets HOME, as Android gives none, so Delirium's xex.key lives in
  persistentDataPath/.config/delirium; delirium_xma_decode stubbed -1: no GTA IV XMA sounds on the Quest yet).
  C# DllImports: UNITY_ANDROID -> "delirium" (Delirium.cs, GtaAnim, Models BspDll, Bike); FbxBlob/BlendFile
  "__Internal" with Plugins/iOS's .c copied into Plugins/Android/src by the workflow (IL2CPP compiles them).
  The workflow adds com.unity.xr.openxr 1.16.1 to the manifest and activeInputHandler 2 only for this build, copies
  ci/android/BuildAndroid.cs (XR Plug-in Management: OpenXR loader for Android, MetaQuestFeature + Touch
  profiles, multi-pass; IL2CPP ARM64, minSdk 29, GLES3) and runs unityci/editor:ubuntu-6000.3.28f1-android-3.
  Manifest now always has com.unity.modules.xr / vr / subsystems (UnityEngine.XR for VR.cs).
- VR.cs (only when XRSettings.isDeviceActive): rig (floor origin) with the camera as head (pose from
  InputDevices CenterEye, also in onBeforeRender); physics hands (Rigidbody pulled to the controller each
  FixedUpdate, teleported when > 0.7 m off; Delirium mover boxes; > 2.5 m/s near a bone: MeleeHit + punch sound;
  grip: nm.Leash nearest part to the hand, LeashAnchor each frame, Unleash on release). Hero auto-added when GTA IV's
  clips load; HeroInput skipped (VR sets hStick, hCamYaw = head yaw, sprint = left stick click, A jump, B drunk,
  right trigger Use); room-scale head motion moves his CharacterController; LateUpdate VrCamera: first person (his
  renderers hidden, rig so the head is over heroPos), third person when drunk/ragdolled/riding (behind and above
  his hips at the yaw you had, smoothed). Right stick: 30-degree snap turns. Y: a world-space menu (TextMesh +
  trigger box buttons on layer 31, the right hand's ray, its trigger): Maps, Characters (Hero / All), + Man, Reset,
  Drunk, Noclip, Slow-mo, Default map; the launcher's error shows there. Launch() is called at VR start.

## VR: removing people, the hero's hands, folders anywhere on the Quest
- Menu: "- Man" (the last one spawned), "Remove all" (everyone but the hero): Game.RemoveMan (unleashed, its body
  destroyed, out of `men`); a VR hand holding someone removed lets go.
- Hands: VrHandMesh cuts the hero's hand + finger triangles (every vertex > 0.5 weighted to bones under
  LeftHand/RightHand) out of his SkinnedMeshRenderers, into the hand bone's space by its bindpose (x lossyScale),
  then turned so the fingers point along the controller's forward and the back of the hand up (up = hips->head
  from the bindposes); the wrist sits behind the grip. Same materials. Rebuilt when the hero changes; the cube
  mitten stays as the fallback. The physics box is unchanged.
- Folders: AndroidFilesAccess (IPostGenerateGradleAndroidProject in ci/android/BuildAndroid.cs) adds
  MANAGE_EXTERNAL_STORAGE (+ READ/WRITE) and requestLegacyExternalStorage. In VR: "GTA IV folder" / "Mods folder"
  (and "Choose the GTA IV folder" when the game didn't start) open a folder browser from /storage/emulated/0
  (folders with default.xex/character.xrt starred, Up, < >, Use this folder). It asks for "All files access"
  (MANAGE_APP_ALL_FILES_ACCESS_PERMISSION intent; adb appops fallback shown). GTA folder -> gameExe = dataDir,
  kPrefExe/kPrefData, Launch(); mods folder -> gmodDir + kPrefGmod (now kept on Android too), RefreshFiles (the
  Android scan also lists .glb/.vrm there).

## VR round 3: body, fingers, climbing, sounds, fixes
- Controllers: the aim pose's rotation ("PointerRotation"; else the grip's turned 55 deg about X) at the grip's
  position: the ray and the hands point out of the controller's front, not up through its ring. The first
  controller's usages and the aim/grip angle are logged.
- Body (VRBody.cs): in first person the hero's body is drawn (head and hands scaled to zero for the drawing); after
  every LateUpdate (VrLate, order 300) the hips go under your eyes (down when you crouch, max 0.75 m), the legs are
  two-bone IK'd to planted feet (on the ground under the clip's feet; a step of 0.2 s when one is 22 cm behind,
  one foot at a time, while he stands), the arms to your hands' wrists. VrEarly (order -30000, FixedUpdate and
  Update) puts every bone back: Delirium and the clips never see the drawing. Standing, he turns to where you look
  once it's 45 deg off.
- Fingers: the VR hand is now a SkinnedMeshRenderer with copies of the hero's hand bones (bind pose from the
  bindposes); each finger chain off the hand is thumb / index / rest (names: thumb|finger0, index|finger1; else the
  one nearest the wrist, the next on the thumb's side); bends about cross(bone dir, palm). Trigger: index, grip: the
  rest, thumb touching a button/stick: thumb; a fist while holding or climbing.
- Climbing: the grip with nobody in reach takes the map (OverlapSphere 9 cm; not loose bodies, ragdolls, hands,
  the hero's mover); the hand is kinematic at that point (in the thing's own frame: lifts work); each frame the
  body moves (heroCC.Move) by anchor - controller, Walk is skipped (vrClimbNow); let go pulling up: a throw.
- Ragdoll/third person: hands parked (inactive, unregistered from Delirium). B while down (drunk, knocked or
  getting up): HeroTakeBack at once, feet on the ground under his hips (RaycastAll, not his own parts).
- Room scale: the head's move goes to him every frame (the 2 cm a frame minimum ate every slow step).
- Hands vs people: a hand slower than a punch (> 0.7 m/s) touching a man on his feet ragdolls him with a small push
  (Delirium's balance); before, standing men only felt punches, ragdolled ones the hands' mover boxes. The hands
  re-register with Delirium if it's made again. Knocks on walls: a sound and a haptic pulse.
- Sounds: GTA IV's XMA decoded on the Quest too: ci/ffmpeg-android.sh (FFmpeg n7.1, xma1/xma2 only, NDK clang,
  cached), native/android/build.rs links libxma.a + avcodec + avutil when DELIRIUM_XMA_DIR is set (else the stub).
  PlayGta falls back to the made-up sounds when a GTA sound has no decoded wave (it was silent before).

## VR round 4: guns, height, sideways climbing, mantling, facing, no body shoves
- Body vs people: no heroBump shove in VR; the hero's CharacterController ignores ragdoll parts near it
  (VrNotIntoPeople: Physics.IgnoreCollision, 5x a second). Only the hands meet people.
- Facing: in VR he faces where you look while moving (Walk: the heroAim-style velocity, yaw to hCamYaw, no GTA V
  starts/turns); going sideways/back uses the strafe clips of that sector (PickClip). Jump works on the spot.
- Height: menu "Set my height" (stand straight): vrEye = the head's height over the floor (kPrefEye). The hero is
  drawn scaled (root localScale, restored by VrEarly) by vrEye / his eye height (learnt while he stands), 0.6-1.6;
  hands' looks scaled the same.
- Climbing sideways: the climb's horizontal move is also put on the rig (the room-scale step of the same frame
  pulled him back). Hanging: knees bent, feet under him. Mantle: a holding hand 30 cm below your eyes with a
  walkable top 15-50 cm past it (normal.y > 0.6, room for a capsule) -> 0.55 s up then over, hands let go.
- Guns: menu "Gun: X" cycles the phone's guns; right trigger fires along the barrel (held: SMG/AK), left trigger
  uses. The gun (GunInHand's) is unparented from his scaled body and held at the right hand (VrGunHold), with a
  kick. GTA V's look: loose w_*.mdl / weapons models under models/ in grandtheftgmod(_0899) beside the GTA IV
  files (or the mods folder), matched by name (w_pi_pistol, w_pi_pistol50, w_sb_smg, w_ar_assaultrifle,
  w_sg_pumpshotgun, w_sr_sniperrifle; no attachments), converted by dmdl_convert (player.rs now takes a loose
  .mdl path: its folder is read as a loose root, Content::add_loose), barrel = longest axis toward the far end,
  length sanity-scaled. Never shipped: read from the user's own folder at runtime.

## The hero's body vs ragdolls (iPhone only), and effects
- HeroBody.cs: on the iPhone (IPhonePlayer, not VR) while the hero is on his feet his mover (heroCC) is also a
  Delirium mover box (Object, 0.42 x 1.7 x 0.42, centre 0.88, no knock-down: the walk-in shove stays heroBump's),
  so ragdolls he walks into are pushed; his CharacterController ignores ragdoll parts (VrNotIntoPeople) so he
  shoves a lying body instead of stopping at it. Unregistered when he's down, riding, flying, gone.
- Fx.cs (+ Resources/DeliriumFx.shader "Hidden/Delirium/Fx": texture x vertex colour, blend modes by property,
  ZWrite off, polygon offset for marks, stereo-safe): textures drawn in code (blob, smoke, star, splat, hole); one
  World-space ParticleSystem per effect (loop on, emission off; ParticleSystem.Emit per particle): blood mist,
  blood drops (collide with the world; FxDropLands' OnParticleCollision leaves small splats, ~12/s budget), sparks,
  dust, gun smoke, muzzle flash (3 stars along the barrel), tracers (stretched, 320 m/s, lifetime = distance),
  shells (bounce). A muzzle point light for 0.05 s. Marks: a quad pool (160, 90 on the Quest), oldest reused,
  parented to kinematic movers (doors, lifts), cleared on FreeMapNow.
- Hooks: Missed() (called for every bullet in every shooting path) -> FxBullet: blood on the struck man (nearest
  part to the line), a splat on the wall behind, a drip below; else the map's impact + hole; a ragdoll part hit:
  blood; shotgun pellets fanned (8, 5 on Quest); a tracer from the muzzle if one fired this frame. Fire / VrFire:
  FxMuzzle instead of the old sphere flash. Punches (hero, VR > 4 m/s, pointer tools): a little blood sometimes.

## Blood from the body: wounds, arteries, falls (FxWounds.cs)
- A bullet into a man: his parts as capsules round bone pairs (kParts, radii 4.5-15 cm, head a capsule above the
  head bone); the shot's line meets the nearest: the entry point on the surface, its outward normal, the exit.
  Burst at the entry (mist, drops back out along the normal) with the body's velocity (hips, FallsUpdate); a gun of
  30+ damage or a shotgun sprays out of the exit too (and splats the wall behind).
- A Wound kept on that bone (local point and normal): bleeds drops 4-8 s (artery 12-20 s), emitted at the moving
  wound with its own velocity, falling and leaving splats (FxDropLands). Arteries (head/neck always; thighs 35%,
  upper arms 25%, others less): a spurt each heartbeat (0.75 s, 1.3 s dead), a 0.22 s stream strongest at its
  start, Sfx.Squirt (synthesised: low-passed noise opening and closing, a gurgle), running drops between beats.
  10 wounds at once on the Quest, 24 on the iPhone.
- Falls: per man the hips' velocity; down faster than 9 m/s then stopped near the ground: drops up, a splat
  (0.45-1.15 m), a wound on the hips (or head from higher, an artery from very high).
- Fixes: blood drops are drawn as stretched red drops you can see in the air (stretch 0.03 x speed x 1.3, 1.8x
  bigger, brighter red, whole till they land); ResetAll clears the wounds (a reset man stopped bleeding only when
  the wound ran out). The spurt's sound is the user's own clip (Resources/BloodSquirt.wav: their recording,
  trimmed to 0.66 s, faded, normalised), the made-up one only if it's missing.

## Blood: one artery, the neck, pools, runs (FxPools.cs)
- Arteries: the neck's only (Neck->Head capsule 7.5 cm, always), not the head's; one open on a man at a time
  (HasArtery); spurts 0.28 s, a drop every 13 ms (22 on the Quest), 2-6.8 m/s.
- Drops landing (FxDropLanded, 25/s budget): near a pool lying the same way (within 0.42 x its size + 3 cm) it
  grows by a 5 cm disc's area (to 1.3 m) and edges toward the drop; else a small pool mark of its own. Floor blood
  from shots and falls is a pool (round uneven texture), so drips build into puddles.
- Walls: a spatter starts 1-4 runs; a drop landing on a wall sometimes does. A run: a streak quad pivoted at its
  top, length L(1 - e^(-t/tau)), tau 2.5-6 s, along the wall's down (60 at once, 24 on the Quest).

## GTA V's melee from Grand Theft Gmod (HeroMelee.cs, GtaMelee.cs)
- Found on the user's PC (D:\grandtheftgmod_0899): the melee clips are in male_move.mdl (lib_male_move_p9.lua etc.:
  "melee_short_0_punch" = gtgl_male_move_melee_short_0_punch, from melee@unarmed@streamed_core.ycd), each blow with
  a `strike = { f0, frames = { 10 points x/y/z a frame } }` (the addon's strike points, inches about the root:
  x forward, y left, z up); the system's data in lua/grandtheftgmod/sh_data.lua (D.melee: no_target, targeted,
  combo, ground.moves, branches, strike_sets, react...), its logic in sh_melee.lua (MEL.find: 4 m, score
  distance + heading; facing for takedowns; prio then bias).
- native/anim: lua_meta parses `strike` (f0, count, 30 floats a frame, m) -> dv_clip_data what=3; test with a
  made-up line (and GTG_MOVE_LUA for the real file: short_0_punch f0 22, 17 frames; 25 clips in p9).
- GtaMelee.cs: at load (after LoadV, VDir = the addon's folder) parses D.melee from the user's own sh_data.lua at
  runtime (nothing of it in the repo): moves (id, clip, prio, bias, dmin/dmax m, amin/amax deg left+, hom
  {distance at the strike, speed}, sb, dmg, branch, heavy, ko, kill, roll/chance, facing, ground, no_run/run),
  chains (multi-line lists joined), strike sets ({point 1..10, reach m}); each clip GetV'd with its Strike.
- HeroMelee.cs: Punch (fists, GTA V clips there, not VR) -> MeleePress: target as MEL.find (4 m, 75 deg of the
  stick's way or his facing; lying bodies for ground blows); candidates: lying -> ground "low"; chained -> the
  current blow's branch ids; else targeted (no heavy; takedowns on a 5% roll; finishers only under 60/200 health);
  Fits(d, a, facing, run), Choose(top prio, bias-weighted); none: nearest-angle directional; no one: no_target
  still/walk/run. The blow as an act: PickClip shows its clip on its own clock; MeleeAct moves him by its curve,
  homing till the strike (yaw onto him at 540 deg/s allowing the clip's own turn; distance to hom[0] at the strike,
  capped by hom[1]); pressed again after 15%: the next (chain) once it has struck; the stick after the strike:
  back to walking. MeleeStrike: the strike frames passed this frame, the set's points in the world against every
  man's capsules (FxWounds' kParts) + 5 cm: MeleeLands once a man (nm.MeleeHit, 55 + 1.6 dmg, 160 for a finisher /
  takedown; health -2 x dmg, a kill move all; nm.Kill at 0; blood sometimes; Sfx.Punch).
- Melee fixes: homing to the blow's own reach (the strike set's points' furthest forward x over its strike frames,
  0.3-1.6 m; + 8 cm: the fist lands just inside his body) instead of the addon's hom[0] (bigger than an arm's
  length: up close he backed off and swung short); hit tolerance +8 cm; blows softer (25 + 0.8 dmg, finishers /
  takedowns 85). Punch is its own button on the right (Aim's place, with fists); Fire for guns unchanged.

## Hostile men (Bots.cs)
- "+ Hostile" (the HUD's top row, Scene > People "Add hostile", VR menu): a man (AddMan) with a Bot: on GTA V's clips
  like the hero (BotsPose in LateUpdate: his clip on his own loop, a quarter-second fade between clips, Apply at his
  own position/yaw; the get-up / ragdoll pose faded in over 0.35 s after he's back). Mind leaves him alone while
  he's on clips; once Delirium has him (any hit: ShootWeapon / MeleeHit / Ragdoll take a body that isn't a doll)
  Mode 1: Mind's ragdoll upkeep, get-up (Rise) -> BotTakeBack; staggered but on his feet 1.8 s -> back.
- Interact > "Hostile NPC weapon" (and the VR menu's "Hostile: X"): kGuns' (PlayerPrefs delirium.hostileGun), every
  hostile re-armed; the gun's boxes built by Hero's GunParts (factored out of GunInHand), held in his right hand,
  pointed at your chest.
- Fists: runs (> 5 m) / walks at you, in 2.4 m and ready: HeroMelee's choice (targeted, no heavy, no takedowns,
  finishers under 60 health; ground blows when you're down), homing to the blow's reach, 55% chains on (branch);
  strike points vs your capsules: nm.MeleeHit (30 + 0.8 dmg, 85 finishers), health -1.5 dmg, blood sometimes.
- Gun: keeps 4.5-13 m (walks in, backs off facing you; strafe clips sideways/back, GTA V's aim idle standing),
  fires when facing you (bursts of 3-6 for SMG/AK, single shots 0.9-2 s apart), spread 0.8-3.5 deg; FxMuzzle,
  PlayGunOf; the line vs your capsules (FxOnBody) unless the map is first: ShootWith(you) (Delirium ragdolls you,
  health), FxBullet with his gun.
- VR in your own eyes (vrOn, !vrThird, heroMode 0): their blows and bullets don't land (sound/fx only).
- Refactors: PlayGunOf(gun), ShootWith(man, ray, gun), FxBullet(ray, struck, gun = null), GunParts(name).

## Objects: GTA IV's swingset glitch (Objects.cs)
- Menu > Objects (new tab, index 10) and the VR menu: "Put a swingset here" (where you look, facing you; 8 at most),
  remove them, Fling power. Built of primitives: three A-frames (the middle pole red), a top bar, two seats on
  chains on HingeJoints to the frame's kinematic body (they swing).
- SwingsUpdate: what's in its zone (local bounds round the frame): men (hips; the hero by heroPos on his clips;
  not while riding), the bike (ridden, parked, wreck), loose rigidbodies. Each one's leaning time vs its own wait
  (0.25-1.5 s, random): the seats thrash (torques) and the frame rattles (Sfx.Impact) meanwhile; then Fling: away
  from the swing +-40 deg, 35-70 deg up, 22-42 m/s x power, random spin; men: nm.Explode from 1.2 m under/behind
  (the hero: off his clips first, Knock, heroRb velocity); the bike: BikeCrash (rider over the bars) or BikeFall,
  the wreck given the velocity; loose bodies: velocity (less for heavy ones). 2 s rest per thing. Cleared with the
  map (FreeMapNow).
- Hostile men, round 2: they climb as the hero does (BotTryClimb: HeroClimb's probes, ledge top, PickClimb's
  clips blended by height, the climb's own way and rise scaled; tried every 0.2 s while moving; no vaults: they
  climb on and walk off); always GTA V's sprint, not the run (Move[3]); with fists near you (8 m) and standing:
  GTA V's melee stance (a named idle loop in D.melee or one of GTA V's names; else the intro's end; else a blow's
  start, held), the pose their blows start and end in. Non-looping previous clips are no longer wrapped in fades.
- Fix: a climbing hostile has no Cur clip; BotsPose read GtaAnim.At(null) and threw, which stopped LateUpdate
  before the hero's pose and the camera (they froze till the climb ended, and his climb was undrawn). The phase is
  only read off Cur when there is one; each bot's pose and mind run in try/catch (logged every 5 s at most) so a
  hostile man can never stop the frame again.

## GMod maps: see-through water
- The water was opaque navy: the map's material names are upper case ("NATURE/WATER_CANALS03"), so `contains("water")`
  missed them and the water got its dark `$fogcolor` with no alpha; and GlbScene draws BLEND as a cutout at 0.5 anyway.
- Now water is found by its shader (Water) or its name in any case. Its picture: the map's own `$basetexture`, else its
  ripples made from its `$normalmap` (lit from above, grey; `ripples()` in native/bsp), else none. Its material:
  BLEND, alpha 0.5-0.55, tinted by its fog colour lifted toward a clear blue-green, `"extras":{"water":true}`.
- GlbScene gives such materials `Hidden/Delirium/Water` (Resources/DeliriumWater.shader): alpha-blended, no depth
  write, both faces, the picture sliding two ways (the map's UVs and world XZ) so it moves, more opaque at a grazing
  look, fogged.
- Checked with `convert` on gm_construct_halloween (ripples from its normal map), gm_bigcity_dusk (no picture: tint)
  and Natural Disaster Survival (rbx/water's own texture).
- Maps converted before this stayed in the app's cache with their opaque water (the cache's name didn't change):
  the cache name's version is now `_w3`, so every map is converted again once (the old copy is deleted).

## Water physics and swimming
- The user: Delirium has water physics; Grand Theft Gmod has swimming clips. Water.cs:
  - A map's water (GMod water: drawn, no collider; materials on Hidden/Delirium/Water) has its level faces kept
    when the map is built (WaterAdd, before the static batching), found by (x, z) on a 4 m grid. WaterLevel(p): the
    nearest surface from a little under p to well over it.
  - Every ragdoll over water gets Delirium's water (nm_agent_set_water through DeliriumRagdolls.SetWater, every
    0.1 s when it changes): down in it he floats face up. A floater doesn't get up in the water (Mind's get-up
    waits for !InWater). The hero knocked into deep water floats 2 s, then is taken back into swimming.
  - A splash (spray, foam and a made-up sound by how fast) when a man's hips go in faster than 1.5 m/s.
  - The hero in water deeper than 1.45 m (his feet in it) swims: the stick slowly, Sprint fast, the water slowing
    every start, stop and turn; his head kept just out of the water (measured off his posed head, so any clip's
    height works), bobbing; Jump at a ledge climbs out (GTA V's climb); 1.2 m deep he walks again. A high fall into
    deep water is a dive in, not Delirium's high fall.
  - Clips: dv_names (native/anim) lists the addon's sequences (male_move.mdl and now every male_*.mdl beside it on
    the same skeleton); GtaSwim.cs picks treading, swimming and fast swimming by name (logged: "[Hero] GTA V's
    swimming clips: ..."). Without them: the fall's clip.

## Fixes after the first swim (the user's five)
1. Blood after a jump (old): FallsUpdate took the hero's clip-driven hips (a jump's landing) for a hard fall and
   gave him a wound, an artery at times, and a pool. Now only bodies off their clips count (not the hero on his
   clips, nor a hostile man on his); a real high fall makes him a ragdoll first anyway. Nor a fall into water.
2. Swimming turned slowly: his speed itself was turned round by the water's drag. Now he turns to the stick
   (eased, up to 300 deg/s) and swims the way he faces; the drag is on his speed only; a sharp turn costs a little.
3. The relaxed swim was the sprint's clip: picked by name ("run" first). Now every forward swimming clip is ranked by
   its pace (its speed, else its root's way a second, else its stroke rate): the slowest is the relaxed swim, the
   fastest the sprint (each logged with its pace). The switch between them is halfway between their speeds.
4. Water far off was pale grey: the shader added white and near-full alpha at a grazing look. Now it keeps its own
   tint (lighter), alpha up to 0.8.
5. Hostile men fell off thin bridges running straight at you. BotNav.cs: a navmesh baked at run time round them
   (NavMeshBuilder.UpdateNavMeshDataAsync over the map's colliders, 90 x 50 x 90 m, voxel 0.12 m, radius 0.3; again
   once they've gone 25 m), a path to you (corners, every 0.35 s), straight only without one or at the end of a
   partial path (then climbing as before); and a ledge guard: no step where the ground half a metre ahead is more
   than 2 m down.
- Then the relaxed swim was a ladder climb (a clip with "swim" in its name). dv_names now gives each clip's GTA V
  dictionary too (the clip data's `from = "....ycd"`, now read from every lib_male_*.lua, as every male_*.mdl is):
  swimming clips are those from a swimming dictionary (else named so), never a ladder's, climb's, dive's or a
  start, stop, turn or exit; the log lists them all with their dictionaries.

## Diving: the "Spinning Diving and Creepy Creeping" addon (Workshop 3795833483)
- The user's .gma (unpacked here only to read it, deleted after): OmniMovement's dive + qProne. Lua: Dive (sprint and
  a direction, or in the air) jumps him (jump power + 76 units/s up; in the air only the push), lying in a pose
  chosen by the way he dives (forward / back / left / right of where he looks) and by holdtype (pistol or not), its
  `omni_roll` pose parameter = eye yaw less the dive's yaw (the "spinning"); the landing keeps him prone 0.5 s, then
  he lies until he moves or stands. Its animations: models/player/wiltos/anim_extension_omnimovement.mdl (GMod's
  ValveBiped), 32 one-frame poses: {forward, backward, left, right} x {middle, left_side, right_side, middle_belly}
  x {rifle, pistol} (read with native/anim's examples/mdlinfo and mdlpose: middle = on his back looking ahead,
  right_side = chest to the left (+roll, looking left), left_side = chest to the right, belly = face down; the
  pelvis 15 cm over the origin). The VManip first-person hands and qProne's prone clips (another addon) aren't used.
- dv_add (native/anim): another .mdl beside Grand Theft Gmod's, its bones onto the addon's by name, every animation
  also as "<prefix><name>" (omni_forward_middle). GtaDive.cs finds the file loose or inside its .gma (dgma_file) in
  your GMod folder / mods / the app's folder (a .gma named like it first, then small ones; the one found remembered),
  on a thread of its own, and loads the 32 poses.
- HeroDive.cs: Dive (a small button above Drunk; C / Left Ctrl) dives where the stick points (aiming: four ways from
  your aim), at least 5 m/s, 4.2 m/s up (in the air +1.9). He flies in the pose, rolled with your aim (two poses
  blended); his mover is low while he lies. Hitting a wall (a sphere cast for his head ahead of his mover too), an
  edge, something over him, a man (MeleeHit on him) or the ground at over 8 m/s: Delirium (Knock) with his speed.
  A clean landing slides to a stop; after 0.5 s moving, jumping, sprinting or Dive ("Up") gets him up: a ragdoll
  from where he lies with Down set, so Delirium's get-up runs at once. Into deep water: he swims.
- First try (the user's screenshot): the dive pose came out bent (torso up, legs out to a side) and didn't roll;
  every clean landing went to a ragdoll. Fixes:
  - extra_onto (native/anim): another model's bone whose parent differs from the addon's (an animation extension's
    pelvis hangs off the model itself; Grand Theft Gmod's may hang off a root bone of its own) gets its model-space
    frame re-expressed under the addon's parent at rest, frame by frame; before, its rotation was taken as local to
    the wrong parent.
  - The roll follows the camera, aiming or not.
  - A landing isn't a hit: when the mover touches down, its brushing the floor's edges (Sides) is ignored; a hit
    needs a steep surface at body height ahead (a sphere cast), "over him" a ceiling really there.
  - Getting up after a clean dive: GTA IV's get-up straight from the lying pose (BeginRise, as from a ragdoll but
    without one), not a ragdoll first.
- Diving into a man threw him far: it was a melee blow of (speed + up) x 60 kg m/s. Now the hero becomes a ragdoll
  0.9 m before him with his speed and his body hits the man (ragdolls of a size share Delirium's world and push each
  other); a hostile man on his clips is made a ragdoll first with a small push (8 kg x the dive's speed).
- Second try (the user): the pose still turns the wrong ways (the roll's sign flipped now; the twist itself needs
  Grand Theft Gmod's skeleton to check: the PC was off). A wall's hit and a man's start the ragdoll 0.2 m and a
  frame's flight sooner (a jerk as the ragdoll met the wall; through the man, made inside him); the man is tested
  against the dive's body line (hips to head), and gets a light shove (10 kg x speed) besides. Landed, he lies and
  rolls over with the camera; the stick, Jump, Sprint or Get up (the Dive button relabelled) stand him up (the user
  had held the stick all along: that was what stood him up at once, and that stays).
- Procedural (the user): a wall at his body's height is a hit anywhere in the dive, low over the ground too (it was
  skipped within 12 cm of the floor) and while he slides after landing (any speed over 0.8 m/s, it took 3.5 m/s and
  the mover's side contact): a dive along the floor into a wall, onto a box with a wall behind, all ragdolls.
- The user's video (frames at 10 fps): pressing Dive while running, he jumped upright in GTA V's take-off and lay
  flat only on landing: Dive had been refused (CanDive wanted no GTA V start / stop / turn clip playing, and running
  one nearly always is), the second press came late. Now a dive cuts those short; its pose fades in over 0.12 s.
- "He lies the wrong way, always, and rolls the wrong ways" (video: dived away from the camera, he lay across it,
  head to the left). The extension's poses are in GMod's model space (facing +X); Grand Theft Gmod's model keeps
  another (GTA V's facing). extra_onto now turns the other model's root frames by the turn between the two pelvises at
  rest (when it isn't nil) before re-expressing them. The roll's sign back to the one the poses say (looking left:
  on his right side); the flip had been a guess against the turned pose.
- The user's screenshot after that: legs up, upside down. Checked against Grand Theft Gmod's own male_move.mdl on the
  PC (test dive_onto_gtg, DIVE_MDL / GTG_MDL): the two skeletons' bones have different axes and the extension's rest
  faces -Y while its frames face +X, so a local rotation can't be carried over. extra_onto now retargets by world
  deltas: each matched bone's world turn in the extension's frame times the inverse of its world turn at rest (the
  rest turned to the frames' facing by the thighs' left-right line), onto Grand Theft Gmod's rest world turn; the
  pelvis takes the extension's place; Grand Theft Gmod's own roots (SKEL_ROOT, SKEL_Spine_Root: unmatched) go with
  the pelvis as at rest (else the spine started at standing height off the lying hips). Checked: forward_middle on
  his back, head ahead (+X), feet behind; right_side chest to his left; belly chest down; left / backward turned.
- male_*.mdl: only male_guns.mdl is read beside male_move.mdl (the rest are 150 MB of first-person and vehicles'
  clips, too much on an iPhone). Swimming takes Grand Theft Gmod's own swim_idle / swim_walk / swim_run by name
  when it has them (the relaxed stroke for swimming, the crawl for Sprint).
- "Ragdolled, I don't meet the NPCs at all": a ragdoll met only ragdolls in its own Delirium world. (1) The hostiles
  on their clips weren't in NM at all: each is a box now (as the hero's own, HeroBody.cs BotBodyBoxes), knocking
  nobody down, gone the moment he's a ragdoll (the bridge drops a ragdoll's own box: his body was in it). (2) The
  hero read his own level round him (the log: "more triangles round where he is"): the whole map's world went only to
  ragdolls in the map's scene; now to any over the map. (3) Read round itself, a ragdoll shared a world only within
  5 m of where that world was made: now it joins any world with a ragdoll within 6 m of it now, the level round it
  added.
- The user (screenshot): "much better", but he dives on his back; wanted the other way. The camera straight ahead
  now lies him on his belly (the addon's middle_belly), turned 90 on his side, 180 on his back. And he snapped into
  the pose: the dive's cross-fade is 0.38 s now (was 0.12), eased in and out (smoothstep; others stay linear).
- The user's video (dived along the floor into a bench's side: he lay with his head in it, no hit; "wooden"; can it be
  procedural: chest in the air with the legs on the ground tips him off, an arm over an edge hangs?). The addon has
  nothing more: 8 still dives (4 ways, rifle / pistol) rolled by omni_roll, 2 prone aim layers (the .gma's other
  models are first-person hands); in GMod it's as still, an ACT_LAND gesture at the end. So:
  - The dive on Delirium (HeroDive.cs DiveDoll): once his body touches anything (landing; a foot, hand, knee or his
    head inside the level: OverlapSphere at those bones; the mover's side at an edge) NM has him with TaskNMPose
    (nm.Pose: his muscles hold the addon's pose, fed onto the bones each frame before the bridge's Feed, rolled with
    the camera), gravity, friction and what he lies on doing the rest. He turns about his length toward the camera's
    roll (nm.Spin by the gap from the chest's way, damped by its rate); his speed along the ground halved by over
    3 m/s within 0.1 s is a hard hit: Balance, his own reactions. Lying, no auto get-up: the stick, Jump, Sprint or
    Get up start GTA IV's get-up from the ragdoll (BeginRise). The animated landing stays for when Delirium refuses him.
  - The flight follows its arc (DiveArc): the pose turned about the pelvis, the leading end up rising and down
    falling (0.6 of the path's angle, -35..30 degrees), eased in over the take-off.
- The user: landing it went plain ragdoll (TaskNMPose's stopAllBehaviours + setStiffness are sent once; the
  balancer's fall, catchFall and the extra reactions set every joint after: the pose was lost). Idea: the dive's
  animation played by the ragdoll (physics-driven animation), the floor met by physics, a hit to the usual physics.
  Now: 0.12 s into the flight NM has him; per agent nm_agent_hold ("fb", 11 flying / 7 lying, damping 1, gravity
  0.5 / 0.15: a floor under the behaviours' tone) and nm_agent_follow ("fb", 1: the joints aimed at the fed pose after
  the behaviours) (bridge: HoldJoints, FollowPose); the take-off's last drawn pose fades into the dive's over 0.3 s;
  the arc from his centre's velocity; his whole body turned toward the pose's root turn by nm.Spin each frame (gap
  x 7 rad/s, at most 7, less the turn he has from his hips last frame, at most 1.2 rad/s a frame), lying only about
  his length (the camera's roll). A hostile on clips within 0.6 m ahead is ragdolled for him to meet. A hard hit
  drops hold and follow and starts Balance.
- iOS build: the ipa job failed twice with GitHub's 'not acquired by Runner' (arm64 Macs' capacity): it runs on macos-15-intel now.
- The user: (1) landing went plain ragdoll (lying at stiffness 7, gravity 0.15 slumped like one; the hard-hit test may
  have fired on touch-down) - he must lie and roll, physics-driven, plain only from high; (2) he shook flying (the
  spin steering set his turn rate from the raw hips each frame); (3) a longer flight went plain (the sandbox's high
  fall: 5.5 m/s down with no floor 2.5 m under his hips; DiveDollUpdate let go on HighFalling); (4) the animation
  should show plainly. Now: hold 15 flying (gravity held off fully) / 12 lying (0.6); steering by the smoothed turn
  (EMA 0.3), 5 rad/s per radian of gap at most 5, 0.35 of the difference a frame, at most 0.6 rad/s, a 5 degree dead
  zone; the hard hit needs over 4.5 m/s lost in 0.1 s from over 4.5; the high fall for the diving hero only past
  9 m/s down with no floor 4 m under; touching down from over 8.5 m/s down lets the pose go (Balance).
- The user: diving from a great height must never turn into the falling ragdoll in the air: Falling() skips the diving hero altogether (landing from over 8.5 m/s still lets the pose go).
- The user: still shaking flying; lying he can't roll where the camera goes; his arms stay at his belly (the addon's
  rifle poses have them out ahead; its pistol poses keep the hands at the belly, GMod's aim layers putting them out).
  - The shake: NM steps at a fixed 60 Hz and the ragdolls were drawn at its last step: at 58 fps some frames a step,
    some two, some none: fast (flying) it judders, the camera on his hips with it. The bridge keeps each ragdoll's
    pose after its last two steps (Capture, after each world step) and draws between them by how far the frame is
    (StepBlend = the clock's remainder x 60): every ragdoll drawn smoothly. The camera follows his centre of mass
    diving on Delirium (not his hips, which turn with the pose).
  - Rolling lying: by his chest about his own length (his hips' left-right line across hips-to-head), toward the
    camera's roll taken from his body's heading now (diveYaw follows his body lying, forward dives), spun by the gap
    x 6 (at most 7 rad/s), half the difference from his smoothed roll rate a frame, at most 1.2.
  - The arms: the rifle poses whatever he holds.
- The Quest build's failure (f4ad2d3) was Unity's licence (exit 198, "No license activation found"), not the code: the
  failed job re-run. The user: "like Max Payne 3", and lying he turned once one way and no further: he should roll
  round and round one way as the camera does.
  - The roll the camera asks for is unwound (diveRollWant: minus each frame's camera yaw change, eased into
    diveRoll); the poses take it wrapped; lying, his own roll is counted on from frame to frame (diveBodyRoll, from
    his chest about his length) and steered toward it by the unwound gap (at most 150 degrees): the camera round and
    round, he rolls over and over.
  - Max Payne 3's shootdodge: he faces where you look and dives the stick's way (ahead face first, back on his back,
    sideways across); time slows to 0.35 while he flies (eased in at 9/s, out at 4/s, in real time, times the menu's
    speed), back lying or hit; the gun on where you look the whole dive (each upper arm turned so its hand points
    at the aim, all within 100 degrees, none past 150; into the fed pose on Delirium, onto the drawn one animated);
    the fire button and crosshair up, firing any time, lying too.
- 4d122a9 broke the build (DiveTime's call put between an if and its else in Game.Update); the user also wants no slow motion: both gone.
- The user's video: at the take-off he crumpled forward where he stood (no flight), then lay spread and spun over and
  over. Checked the SDK offline (default.xex staged again; /tmp/ft/ft2.c): stopAllBehaviours + nm_agent_hold("fb",
  15, 1, 1) + nm_agent_follow("fb", 1) holds a recorded pose to 3-7 degrees on the floor and in the air (relaxed:
  27-47, TaskNMPose alone: 21-29): the follow works. Two bugs of mine: (1) the hero's own body box (HeroBody.cs, a
  mover on his mover, knocking down) went away only next frame, after NM's first step with it inside his new
  ragdoll: a box hit and its reaction (the crumple); now HeroRagdoll drops it at once. (2) The lying roll read his
  chest after the dive's pose was written over his bones (the pose's own roll, not NM's): it spun him on noise; now
  it reads NM's body first.
- The user: "it's coming out as rubbish". Agreed: the physics-driven dive was being built blind (no Unity here; each
  try a 20 min build and a video). Back to the animated dive (as Max Payne 3 itself: flight and lying animated,
  Euphoria only on a hit), keeping what worked: hits (walls, edges, men, a ceiling, the ground from high) to
  Delirium; the endless roll with the camera (the poses take the unwound roll wrapped: belly, side, back, side,
  belly, on and on); facing the camera, diving the stick's way; the arms on the aim; firing; lying till Get up.
  DiveDoll (the hold/follow ragdoll dive) stays in HeroDive.cs, unused, for when it can be tried on a PC build.
  DiveWallAhead casts at two heights (0.22, 0.42 m) from 0.3 m behind him (a cast starting inside the bench missed
  it); sliding slower than 0.8 m/s into a wall he stops at it.
- The user may buy Max Payne 3 (their own copy) for its shootdodge clips: RAGE like GTA IV/V; OpenIV opens its
  archives (textures, models), no animation export found: the clip format to be read from their files first.

## Max Payne 3's shootdodge (the user bought the game for it: D:\Steam\steamapps\common\Max Payne 3)
- Read from the user's copy (staged pc/anim/clip.rpf, MaxPayne3.exe, a ped's .rpf). RPF4: as RPF2/3 (16-byte entries
  after 0x800, a name table), the table AES-256 ECB, 16 rounds a block, the key in MaxPayne3.exe at file offset
  0x12a8cc4 (found by trial on the root entry: [0, n-1, 0x80000001, n-1]); offsets in 8-byte units
  (& 0x7FFFFF00); resources "RSC\x05" version 0x23 + zlib (delirium_data::resource::parse reads them).
- clip.rpf: 272 clip dictionaries (.wcd). The shootdodge: mped_{pstl,rifle}_core.wcd (sd_launch_{fwd,bkw,left,right,
  bkwl,bkwr} + _aimup/_aimdown, 1.27 s each, take-off to lying on the floor, its mover carrying it ~5 m; the prone
  poses (one frame): prone{back,forward,left,right}_aim{forward,left,right}{,up,down}, pronebackcrash,
  pronebackleft/right, proneforwardleft/right), getups_{pstl,rifle}.wcd (getup_{faceup,facedown,faceleft,faceright}
  _start_aim{fwd,left,right}, the _end_ halves, sd_quickgetups_*).
- The format, worked out on the data and read off the game's own decoder (MaxPayne3.exe 0xe98f40, capstone):
  crClipDictionary (atMap of 59 buckets: hash, crClipAnimation*, next); a clip: name at +8, its animation at +0x28,
  start/end seconds +0x2c/+0x30 (an animation holds several clips one after another: they jump at the joins);
  crAnimation: frames u16 at +8, duration +0xc, blocks at +0x28 (count u16 +0x2c); a block: size, 0, u16 0, u16
  frames, u16 tracks; a track: id u32 (bone tag | kind << 16: 0 position, 1 rotation, 5/6 the mover), size u16
  (words), four i16 word offsets of its channels from the track's start (negative: shared with an earlier one), four
  channel kinds, a quaternion flag, the left-out component (1-4: w = +sqrt(1 - the rest)). Channels: 1 a float;
  3 quantized (q, offset, u16 words, u16 bits); 4 indexed (q, offset, words of indices, words of table, index bits,
  value bits; indices then the table); 7 chunks of 32 frames (c1 offset bits, c2 value bits, c3 low bits, chunks;
  the offsets and the values word-aligned tables, then per frame: n zero bits and a 1, c3 more bits MSB first
  (n << c3 | them), a sign bit if not 0; inc += d, v += inc). Checked: every rotation track of three dictionaries a
  unit quaternion (4343/4343 mped_pstl_core), stick figures of the launches, prone poses and get-ups as a man.
- The skeleton: a ped fragment's (strm_mp_dlc_spp.wft) 112 bones, 0xE0 each: name, parent, index/id (u16 at
  0x14: the tracks' tags: Char_Pelvis 0xc018...), local position 0x20, rotation 0x40 (metres, Z up; the rest faces
  -Y, the clips +Y; the ground 0.955 m under the pelvis: ROOT_DRIVER).
- native/anim/src/mp3.rs reads all that; examples/mp3dat writes maxpayne3_shootdodge.dat (MP3S: the skeleton, 259
  clips, 4.3 MB) from the game's folder; dv_add_mp3 (the file, or the folder itself) bakes it as a model beside
  Grand Theft Gmod's (bones renamed ValveBiped.Bip01_*, inches, the root turned -90 about Z to face +X, the ground at
  0) for extra_onto, each clip's mover as its clip data's way (a sample every third frame). Test mp3_onto_gtg:
  launch_fwd ends on his belly head ahead (+X), launch_bkw / proneback on his back head behind, launch_left head to
  the left (+Y), the poses on the ground.
- HeroMp3.cs: Dive (with the file found: beside default.xex / the Grand Theft Gmod folder / a picked GMod folder)
  launches the stick's way from the camera, carried by the clip's mover, aimed up / down by the camera's pitch; down:
  the prone poses, his head kept where the launch left it, the two poses either side of the head's way wanted
  blended (each pose drawn the way it aims: the camera's), up / down by pitch; past a side's reach he rolls to the
  set that reaches (the back's go all round). Get up: the get-up start nearest how he lies (head, chest) and the
  camera, then his own clips faded out of its last pose. Walls, men, a long fall: Delirium (DiveHit). The omni dive
  stays for without the file.
- Fixes after the first try (he dropped instead of flying, the left launch went right, a rifle's dive didn't play):
  the launches are MP3's at floor level (the root rises ~0.5 m, f28 its top, f38 lying; the mover starts at f7, flat:
  the game's capsule does the flight). Now: the clip's steps up to the take-off (Mp3Analyze: the mover starting), then
  a leap (3 m/s up, gravity 8 in the dive) carrying the launch's speed x1.15, the pose up to its top (the hips'
  highest) held while he's up, the rest (onto the floor) once he lands, then the prone set lying most like his last
  pose. In the air he aims where you look: the pose blends the two launches whose travel-from-aim brackets his (the
  redirectlaunch clips' idea). The mover's rotation (track kind 6) frames the travel: the left launch's mover is
  turned 180 (its +X travel is his left). A rifle's launches are only its arms (10 tracks: the rifle held on the
  pistol's dive) and some prone poses miss the fingers: mp3_fill makes them whole from the pistol's clip / the
  rifle's aimforward pose (root and mover from the base).
- The take-off is now his feet leaving the floor (feet and toes 10 cm over where they stood, after the mover starts;
  fallback: the crouch's lowest + 2 frames), not the mover starting (f7, still in the run-up's crouch: he flew off
  bent). Higher and farther, as asked: the leap 4.2 m/s up (gravity 8: ~1.1 m, ~1 s up), the launch's speed x1.45.
- The forward launch took off at its run-up step (f10: both feet ~10 cm up for a moment). Measured on the MP3
  skeleton (FK of the .dat): the feet leave for good at fwd f23, left/right f24, bkw f20. The take-off is now both feet
  and toes 14 cm over where they stood three frames running.
- Settings > Dive (Max Payne 3): leap height (0.2-8 m, default 1.1: the leap's speed sqrt(2 g h)) and distance
  (30-300% of the launch's speed x1.45). Falls in the dive (Mp3Drop) go by the height fallen from the top of each time
  off the floor, as a ledge's: from 4.5 m the landing is Delirium's (a leap set that high lands hard), also after
  sliding off an edge landed / lying / getting up (it wasn't: no ragdoll on the "second" landing). Only when he
  touches the ground: never the high fall in the air (the user).

## Dummy Lab's blood and bullet damage (the user's copy: D:\GAMES\dummylab, PhysicsLab, UE 5)
- What's there: PhysicsLab-Win64-Shipping.exe with its .pdb shipped beside it (297 MB: every C++ name and struct
  layout). llvm-pdbutil dump --publics / --types (field lists filtered by class name), angr's decompiler on single
  functions (CFGFast over the function's range, callees named from the publics; ~90 s each), capstone for the rest.
  Content in IoStore (.utoc/.ucas 2 GB, not read: the logic is all C++).
- How it does it (classes): ULabFlesh (a voxel volume of each body in its bind pose: Min, Voxel, Dims, slices packed
  in a 2D texture Columns x Rows, 4 bytes a voxel; bullets carve capsules out of it, CarveCapsule; the cavity walls a
  generated skinned mesh, FleshInner), ULabDismemberment (AddHole/AddDent/BruiseSkin/Sever/Explode; holes' caps
  built by ULabGoreCap), ALabBlood (FBodyGrid: blood on the body in a bind-pose voxel grid, 1.5 cm voxels, RGBA8:
  PaintBody adds (1-d^2)^2 * amount, stretched downward; runners (FDrop: radius 0.35-0.6 cm, stick time from its
  volume) run down the skin and drip; wound jets (FStream), mist, gibs, floor pools by a wave sim on render targets,
  wall/surface paint), ULabMedicalComponent (a full physiology: wounds with bleed rate and clot half-life, arterial
  rates per region, organs). The body material samples it all by the pre-skinned (bind pose) position; params
  CutP/CutN/CutE/CutR, CutO0-7/CutW0-7, SkinPale/SkinBlue, BodyBlood, Flesh*, Holes.
- Made here from scratch the same way (FxGore.cs, Resources/DeliriumGore.shader): each mesh of a man gets its
  vertices' bind pose places (metres, his hips' bind space: bindposes[hips] * bindposes[k]^-1 ties every bone; a
  rigid mesh on a bone through that bone) as UV3; his materials become Delirium/Gore copies (texture, colour,
  cut-outs, toon light, the material's own culling). A bullet: a tube in bind pose space from in to out (or
  stopped inside: a small gun in the trunk, a pellet), clipped in the shader, the exit wider for a big gun (torn),
  a dark ring; back faces seen through a hole's mouth (its in/out on the skin in the world each frame, the eye's
  line through it) dark flesh, other back faces as the material had them. Blood: an RG8 Texture3D over the bind
  pose (1.8 cm, at most 112 a side, uploaded whole at most 5 times a second), painted round the hole, sprayed round
  an exit, seeping round a bleeding wound, and runners (FxWounds' bleeds): a drop on a part's capsule going the
  way down along it, onto the next part, painting a short tube through the capsule's surface (whatever skin or cloth
  lies there takes it), dripping off the underside. Bruises from blows (green). Pale with the blood lost.
- First try on the phone: the holes see-through (the sky through the mannequin): the back faces were drawn as
  flesh only when the eye's line passed a hole's mouth (the kParts capsule's surface point: not where his skin is,
  so seen from aside it missed) and clipped otherwise (his material culled its back faces). Now: his skin's mesh
  (the main one: closed) draws every back face as meat (only seen through a hole anyway); other meshes (clothes,
  open) where the eye's line comes within the hole's width of its whole tube in the world (segment to segment). The
  meat: fibres, blots, a little fat, a wet glint, darker near the bullet's channel; a thin meat rim round each hole.

## Cartoon explosion (2026-12-25)
- Assets/ToonVFX (the stylized-vfx-master kit: ToonBlast, ToonRamp, ToonBlastGeometry, shaders in Resources so
  they ship; the editor menu in Editor). A cel-shaded 3D blast: 0.2 s small ball winding up, a white flash and a
  spiky star, hot puffs cream to yellow to orange to red, a curl ring on the ground, smoke going pink-maroon, the
  cloud eaten open with holes and curls instead of fading, bits, a point light. All motion in vertex shaders.
- Game.Blast spawns it on the ground under the point (scale radius/8, 0.3-1.5), and on its impact moment (onHit,
  0.2 s) throws the men and plays the boom. Settings > Blast: Flash (the old sphere at once) / Toon fire / green /
  magenta, saved (delirium.blastLook). No light on Quest.
- Not yet run in Unity here; quality levels with MSAA 0 give its edges a little jag (AlphaToMask).

## Burning men, cartoon (2026-12-25)
- FxBurn.cs + Resources/DeliriumBurn.shader (stylized-vfx-master style). Whenever a man's FireLeft > 0 (the Fire tool,
  or a blast's fireball) he burns visibly: 11 flames on his parts (the back's the biggest; three soft tongues each,
  five flat tones cream/butter/tangerine/coral/rosy rim, swaying ~0.35 Hz, breathing taller-thinner/shorter-rounder),
  leaning away from his motion (they stream behind him in flight), catching from his middle out with a soft
  overshoot; drops of flame break off the tips and rise cooling and eaten away; small slender embers; smoke puffs of
  round balls (lilac shadows, a warm underside near the fire, eaten open at the end); a soft halo and a glow on the
  floor (raycast under his hips, his own colliders skipped). Out: each flame shrinks away (ease in) and leaves a puff.
  In water: out at once in white steam (Mind). One mesh of quads for all, CPU-sorted far to near, one draw.
- Blast: those with a part (hips, chest, head, hands, legs, feet) inside the fireball at the boom catch fire (the toon
  cloud: 2.6 x scale out from its middle, 4.2 x scale high; the plain flash: radius x 0.35); others only thrown.
  Settings > Blast: "Its fireball sets them alight" (delirium.blastFire, on).
- Checked by eye only through a CPU port of the shader's shapes (numpy); not yet run in Unity.
- 3D rework (same day): the flames are now 3D (Resources/DeliriumBurn3D.shader, instanced): each a lathe of a middle
  tongue and three shorter round it leaning out, bent along a curve root -> bend -> tip in the vertex shader; coloured
  by N.V (middle hot, rim red, the same from every side) and height; inside (through a hole) coral. 28 flames per man
  on his surface (round each limb in the bone's frame, round/on his head), those on his underside dwindling (lying,
  tumbling). Motion: each flame's tip is a point on a spring (k 70, d 8.5 against his own velocity) toward where the
  air leans it (up, back from his motion, the tip more than the root): it trails behind him, stretches long and thin
  when fast (volume kept), ripples harder, and when he stops swings past upright and settles. Drops (one tongue, tip
  trailing their flight), puffs (four balls, toon-lit from up left of the eye), embers (octahedra) all 3D; only the
  glow (Resources/DeliriumBurn.shader) is a soft quad.
- Gotcha: the curve's cross-section basis must turn like the lathe's (x, y, z) -> (bx, tg, bz) with bx = tg x bz,
  else the mesh is mirrored, its faces look inward, and the whole flame shades as its inside (all red).
- Checked by eye in a three.js port of the same shader and spring (Chrome, SwiftShader): standing from two sides, a
  7 m/s run, 0.12 and 0.4 s after a sharp stop, lying. Not yet run in Unity.
- First try of the 3D fire on the phone: only the glow, no flames. DrawMeshInstanced needs the shader's instancing
  variant, and GraphicsSettings' m_InstancingStripping 0 ("strip unused") drops it from a build when no material ASSET
  has instancing on (ours are made in code). (The build log couldn't be read from here; a compile error was ruled out
  by compiling the shader with glslang.) Now no instancing: 32 copies of each shape in one mesh, their numbers in
  float4[32] arrays (one MaterialPropertyBlock a draw), positions in world space, huge bounds. VFACE gone too (inside = N
  away from the eye). The glow sits behind him, not across his limbs.
- Check: the .shader's own HLSL (a small UnityCG shim) -> glslang -> spirv-cross -> WebGL2, drawn with the C#'s meshes
  and arrays. The CI log now prints shader compile errors ("shader errors: N").

## Blood, redone as a liquid (2026-12-26)
- One lit model for all of it (Resources/Blood/DeliriumBlood.cginc): thin bright, deep nearly black (exp of its
  thickness), Fresnel mirror of the ambient (warm-tinted: a blue sky over red goes mauve), a hard sun glint, dries brown.
- In the air (FxBlood.cs): bursts sculpted in Blender 5.3 (Tools/blender/blood_bursts.py on the user's PC through its MCP,
  D:\delirium repo\Blood-VFX): fingers + a film between them that tears in holes + threads that pinch into drops, points ->
  SDF grid -> fillet -> mesh, 8 bursts (Entry x2, Exit x3, Punch, Crown x2), 9-15 frames at 30 fps, packed in
  BloodBursts.bytes (positions u16, normals and speeds s8, thickness u8). A vertex's speed carries it between frames
  (smooth in slow motion); gravity and the body's speed move the whole burst (all launched at once). An artery's spurt:
  a tube through points on their own ballistic ways, 150 a second, beading after ~0.1 s (it must start at its fastest
  and ease off, or what follows overtakes the front and the tube folds). Drops: lit round impostors. Mist: torn noise.
- What it leaves (FxPools.cs, DeliriumBloodMark.shader): BloodMarks.png (Tools/blood_marks.py: 4 x 4 cells, RG normal, B
  thickness, A distance to the edge): straight drops, slanted ones (cell and stretch by the angle it hit at, the tail its
  way on), spatters, a splat. A second drop in one place starts a pool; pools creep out to what they've taken, ring when a
  drop falls in, run together when they touch, dry from the edge in. Runs: drawn whole by the shader (wander, a fat head,
  a drained trail), going by fits and starts. A wound close over the floor feeds the pool under it (Ooze).
- On him (FxGore.cs, DeliriumGore.shader): runners leave threads thinner than the volume's 1.8 cm voxel (each voxel keeps
  how far inside the thread it is: the edge falls right between them; before, thin runs broke into dots), wander, hang; the
  blood stands up (normal from the screen's derivatives of its height), wet, dries 25-95 s after the last bleed.
- Textures are data: Assets/Editor/BloodTextures.cs imports Resources/Blood/ linear.
- Checked: C# against Unity stubs; every blood shader (the gore one wrapped) compiled with glslang and drawn in WebGL2 with
  the real files. Not yet run in Unity.
- Pools jumped when an artery poured on them (the user saw it; the preview had been checked by stills only): two that met
  were made one by moving the bigger and changing its outline. Now nothing merges: pools near each other each draw the
  same field (all of them flowed together with a smooth max, in the order of their numbers, up to 16), each only where it's
  the nearest, the floor's noise anchored to the floor (_Off, quads all turned one way). A new one starts from nothing;
  one goes only when it's deep under another. Dryness and rings blend over the same field. When a pool's object is reused,
  those round it are redrawn (or a hole is left where it was). Checked frame by frame (outline shift per frame), not by stills.

## The soft look, and the frame cap (26 Dec 2026)
- **The cap dropping when the phone got hot was Unity's own setting**: ProjectSettings `adjustIOSFPSUsingThermalState: 1`
  (30 at "serious", 15 at "critical"). Off now, and the two numbers are 120 in case something reads them. SettingsUpdate
  also puts `targetFrameRate` back to what's picked whenever it differs (not in VR). iOS itself can still go lower
  (Low Power Mode, a very hot phone): nothing in the app decides that.
- **Look.cs** (Settings > Look): a painted sky with a sun and slow clouds, three hours (day, golden evening, pink dusk),
  sky/side/ground light to match, haze, a land round the floor (meadow, hills, trees, stones: 3 meshes, no colliders),
  tiles and painted blocks, sharper soft shadows. Off = the plain sky and light.
- Shaders in Resources: DeliriumSoft (everything the sandbox is made of), DeliriumSoft.cginc (the light, shared with
  DeliriumLit and DeliriumGore through the global `_SoftLook`), DeliriumSoftSky, DeliriumPost.
- **The post chain** (glow, corner shade, colours, vignette) runs in OnPostRender on the `view` texture and writes
  `finished`; DrawView draws that. No OnRenderImage: it once hid the IMGUI buttons on the iPhone. Not in VR, not on Quest.
- Corner shade at half size: a half-size pixel's middle falls exactly between two of the depth's, and rounding picks now
  one, now the other: a grey line across the screen. `_Lens.zw` moves it onto a pixel's middle.
- Fog: the scene has none, so automatic stripping would drop it; GraphicsSettings keeps linear only.
- A map with its own .env starts from PlainLook; one without gets the soft sky and light, no haze.
- Checked: the shaders themselves (HLSL -> SPIR-V -> WebGL) on a copy of the level, a 360-frame turn round it at the
  three hours; Look.cs and the Fx files compiled against stubs. Not run in Unity here: CI's log is the first compile.

## Shots, dust, blows; Reset cleans the blood (26 Dec 2026)
- **Reset left the blood**: ResetAll only stopped the wounds; FxClearMarks was the map change's. Now FxClean (FxFeel.cs):
  marks on the map, what's in the air, the holes, blood, bruises and pallor on every man (GoreClear, shown at once), cases,
  dust. "Reset here / pose" clean that man and close his wounds.
- **Dust and smoke** (FxDust.cs, Fx/DeliriumDust.shader): Tools/fx/dustsim.c is a small 3D smoke solver; four runs of 64
  frames baked with their light from six sides (DustA, DustB) and each pixel's motion (DustFlow), so they take the sun and
  sky of whatever hour and stay smooth in slow motion. Quads in one mesh, faded into the surface by its plane (no depth
  texture needed). `First`: the frame a puff starts at; at 0 it's a round ball (cotton wool under a falling man).
- Bodies: Contacts (Sounds.cs) tells where a part came down and how fast: a ring of dust; parts that slide leave a trail;
  every Sfx.Land a small ring.
- **Bullets** (FxHits.cs): by surface. A map's is told by its material's name (submesh by the hit's triangle), the
  sandbox's is stone. Marks: Tools/fx/marks.py (slopes, tone, shape), lit. Chips and spent cases (FxBits.cs) fall, bounce
  and settle by their own rays, one mesh; the cases ring (Sfx.Case), metal pings (Sfx.Ping). Water: a column.
- **The gun** (FxGun.cs, Fx/DeliriumGunFlash.shader): the flash marched through a box, 18 steps (Quest 9), shape by gun.
- **Blows** (FxFeel.cs): time held 45-95 ms (not in slow motion or VR), dust off the clothes, sweat, the camera's kick.
  The shake moves the camera only between OnPreCull and OnPostRender: aiming never sees it. Settings > Impact.
- Checked: the real C# files run under mono on a floor and a wall, what they drew rendered in the browser with the real
  shaders, frame by frame. Not run in Unity here.

## The rest of the effects: blast's aftermath, slow motion, the bike, the air (26 Dec 2026)
- **After a blast** (FxBlast.cs, on the boom): a wave of dust along the ground, pieces flung, some trailing smoke (Bit.Smoke),
  a scorched mark (Tools/fx/scorch.py; Hole shader's _Ember: its cracks glow out over 10 s, in the blast look's colour)
  that shrinks till all its edge has ground under it, smoke off it for 8 s. In water: columns instead.
- **Slow motion** (FxSlow.cs, the post shader's last pass): time eases to its new speed (SetSpeed no longer snaps it), a
  ring runs out, quiet cool edges, colours part; a bullet's way stays bent 0.3 s: up to 6 segments, each a tube of rings in
  metres (perspective-correct along it). Settings > Impact.
- **The bike** (FxBike.cs): db_step now gives the tyres' slip in out[28], out[29]. Smoke, rubber strips (one mesh, 520
  quads), dirt off earth, a landing's dust; the wreck's lowest corner scrapes: sparks, a scratch, a sound.
- **The air** (FxAir.cs, Fx/DeliriumAir.cginc): one wind for the grass, the trees (Soft's _Sway by vertex alpha), smoke and
  leaves; a blast's wave bends the grass, men part it. Specks of dust in the sun on any map. Settings > Look > Wind.
- Sparks are laid over what's behind them, not added: on a sunlit floor added light was lost.
- Trees stood on the floor's corners (the ring they're placed in starts at 50 m, the corner is at 56): kept off.
- Checked as before: the real C# under mono, the real shaders in the browser, frame by frame. The bike there is a box on a
  made-up path: its real slip numbers are to be seen on the phone. cargo couldn't fetch here: CI is lib.rs' first build.

## The bullet's camera and grenades (26 Dec 2026)
- **The bullet's camera** (FxKillCam.cs, Fx/DeliriumBulletAir.shader), after Max Payne 3's: a hero's shot that's going to hit
  is held back (KcTake in Fire); time drops to 0.05, the camera goes from beside the muzzle to behind the bullet, the hit
  itself (blood, reaction, damage) happens as it gets there (KcStrike), then 1.35 s on him at up to 0.42. Its clock is real
  time. TimeWant replaces `speed` wherever time is set (SlowUpdate, Hold). Settings > Impact: Off, Killing shots, Every hit
  (unlimited health: no killing shots, so only Every hit shows it). A tap skips. Not in VR, on the bike, through a wall.
- The hero's camera is worked out as ever and kept; the bullet's is put in at the end of LateUpdate and taken out first
  thing in Update (KcSwap), so aiming and the gun's way never see it.
- Under 1.3 m there's no ride, only the look at him. An automatic: 2.6 s between two.
- **Grenades** (Grenade.cs, Fx/DeliriumArc.shader): hold Nade (G), aim with the same finger, let go. Own flight
  (GrenStep: a sphere cast; the drawn way uses the same step), bounces, rolls, fuse 3 s (Menu > Blast), then Blast with
  `hurt`. Hostile men run from one on the ground; the standing ones look at it.
- **The throw's clips** (GtaGren.cs): GTA V's weapons@projectile@, in the addon's male_heavy.mdl (lib.rs opens it now beside
  male_guns.mdl). As weapon_gtg_grenade.lua plays them: pull_pin 0.4 s, aimlive (level / up / down by the camera's pitch),
  then by the look and the way he goes: over the shoulder (m and h blended: 1 - 1.66858792 (1 - phase), phase from -70 to
  60 degrees), under the arm from 18 degrees down, forward / back / left / right on the move; leaves the hand at the
  addon's `fire` times. Standing, the clip has his whole body (GrenFrames before Apply); walking, only the upper one.
  No male_heavy.mdl: GrenArms, the sandbox's own throw.
- The clips were seen here: the real GtaGren.cs, Grenade.cs and lib.rs (built for Linux) on the user's own files.
- Checked: the real C# under mono with the real shaders in the browser, frame by frame. Not run in Unity here.

## Molotovs; the dead stay dead; fire's reaction ends with the fire (27 Dec 2026)
- **A dead man shot again came back to life** (lay stiff, never got up): ShootAlong / Shoot ran nm_agent_task_shot on him,
  and its shot task sent its behaviours every step after Die's stopAllBehaviours (the shotgun's already checked was_dead).
  The package now treats a dead agent (nm_agent_is_dead) as a corpse: shots and blows (MeleeHit) only push
  (Doll.PushAt), a blast throws him and its task is stopped at once, and fire, tasers, high falls, near misses, React
  (but for start=false / stopAllBehaviours) and the Task helpers do nothing. Die stops every task first (nm_agent_task_stop).
- **Fire after death**: Mind kept calling OnFire(true) on a dead man while FireLeft ran (and the fire task's own
  update went on with health 0). Dead and alight: the flames burn out on him, no OnFire, no task (Die stopped it).
- **Fire out, still reacting**: OnFire(false) only told the task it was out; GTA's on-fire task then plays on till he's
  down and up. Game.FireOut: the task stopped, stopAllBehaviours, then bodyBalance if he's standing, bodyRelax if
  he's down (Mind gets him up). Water and the Fire tool use it too. OnFire(false) with no task running is now nothing
  (it threw NM_E_STATE).
- **Molotov** (Molotov.cs; Grenade.cs's throw): no pin, a lighter's flick,
  the bottle (a lathe, brown glass, the fuel showing, a rag) with its rag's flame (FxBurn's flame) and a dark thread of
  smoke. It breaks on whatever it meets: glass (Sfx.Glass, shards as Chip bits), a whump (Sfx.Fireball; GTA IV's
  "MOLOTOV" sound if your audio.rpf has one by that name), a burst of flame, embers and hot smoke. The fuel runs down to the
  ground and along the throw: 12-22 flames in an oval up to 2.2 m, growing in from where it broke, about 9 s, the edges
  out first; embers, drops, black fuel smoke, a glow on the ground; a scorch under it (FxBlast.ScorchPlace, taken out of
  BlastAfter). On a man: he's alight. In the fire (any of kBurnTouch's bones low in a flame, every 0.2 s): Ignite, the
  sandbox's own burning (its reaction, its damage, water puts it out). Into water: a splash and a hiss, no fire. The
  hostile men keep off it (FireNear, with GrenNear).
- The throw's clips: GtaGren.LoadMolotov looks for GTA V's molotov among the addon's clips (dictionary or name with
  "molotov"); the log lists what it found ("GTA V's molotov clips: ..."). What it lacks is the grenade's (the times
  scaled to the clip's length). Not seen here: the user's addon wasn't reachable from this session.
- Checked: C# syntax (tree-sitter) only; CI's Unity build is the first compile.
- The user: no grenade or molotov buttons on the screen; they're weapons in the menu's list. Menu > Interact > Weapon now
  lists Grenade and Molotov after the guns (Game.heroThrow: 1, 2; the weapon itself goes to fists, his hands empty).
  While one is picked, the right button (Punch's place) is Throw: hold, aim with the same finger, let go; F on a
  keyboard. Nade's button and the G key are gone. A gun picked any other way sets heroThrow back to 0.
- The first push didn't compile: Molotov.cs's `pools` was FxPools.cs's blood pools' name (CS0102): `firePools` now.

## Garry's Mod weapons (SWEPs) from your addons, their own Lua (27 Dec 2026)
- **The Lua**: MoonSharp 2.0 (pure C#, an interpreter: no JIT, IL2CPP-safe) vendored in Assets/Plugins/MoonSharp, patched
  for Garry's Mod's Lua (README.txt lists it): `!= && || !`, `//` and `/* */` comments, `continue`, a goto to a label
  at its block's end over locals, Closure.DefinedAt, stack overflow as a Lua error, the VM's stacks cropped back after
  a failed call. Assets/Resources/Gmod/gmod.lua.txt is Garry's Mod's library on the game's "host" functions (`__h`):
  Vector/Angle/VMatrix/Color, enums, hooks, timers, convars, net (straight to its receiver), sound scripts, entities
  (Entity/Player/NPC/Weapon/PhysObj metas), FireBullets with its Callback, traces, BlastDamage, util.Effect (an
  addon's effects run, the engine's mapped), ParticleEmitter, scripted entities, weapons.Register with bases,
  DEFINE_BASECLASS, CUserCmd/CMoveData for the move hooks (TFA runs its weapons from FinishMove).
- **Realms**: single player. Autorun runs as the server (autorun/, autorun/server/) then as the client (autorun/,
  autorun/client/); a class's files run once per side and are merged by where each function was defined. At run
  time SERVER is true, CLIENT false; a hook, timer or net receiver made by the client's files runs as the client, and
  the HUD and effects too (TFA's sounds only play with CLIENT false in single player).
- **Tests** (mono, a host that logs what the Lua asks): M9K's 4 packs, 105 weapons: load in ~0.3 s, fire, reload,
  iron sights, M79 grenade to BlastDamage, no errors left. TFA (CoolOppo's current base) with TFA Small Arms and the
  BF4 pack: 38 weapons, fire with their sounds, muzzle particles, penetration, reload (+1 chambered), no errors.
  ArcCW base loads (no ArcCW weapons to try). The old TFA base's own penetration bug (sets vector_origin.x to a
  vector) errors as in GMod.
- **Native** (native/bsp/src/weapon.rs): dgma_extract (lua/ and sound/ to the cache, and _files.txt: what the addon
  has), dmdl_info (a view model's sequences: activity, length, sound events), dmdl_static (a world model as .glb in
  the gun's frame: +X barrel, +Y top, grip at the origin, the muzzle found; a prop in Source's axes), dsnd_decode
  (wav, ADPCM, mp3, ogg: symphonia, pure Rust).
- **The game** (Gmod/GmodWeapons.cs): the addons read on a thread at start (gmodDir, the mods folder, the app's
  folder; a .gma unpacked once). Menu > Interact > Weapon: "Garry's Mod weapons", by category. The hero: the gun is
  always up; Fire = IN_ATTACK, the Aim button is Alt (IN_ATTACK2, held: sights, scopes), Reload under Fire; F, the
  right mouse button, R on a PC; Quest: right trigger, left trigger Alt. Without the hero, the Shoot tool fires it at
  the pointer. Bullets: Pick + Delirium's reaction (ShootWeapon on the gun's own row, damage scaled to the bullet's),
  the world (Physics.Raycast, props pushed); explosions: Blast with the weapon's radius and damage; projectiles and
  props: GameObjects with their model and a Rigidbody, collisions to PhysicsCollide; sounds: the addon's files,
  decoded natively; zoom: SetFOV on the camera; ViewPunch/SetEyeAngles on the hero's camera.
- Checked: C# type-checked (Roslyn, Unity 2021 reference assemblies) with the whole game; Lua run under mono. Not yet
  seen in Unity: CI's build is the first.

## GMod weapons, round 2: Mods > Weapons, what they draw, scopes, the view model's look (27 Dec 2026)
- **The user's addon** (Robotboy655's Nyan Gun): its server half stopped at `resource.AddWorkshop` (no `resource` library);
  its tracer and impact are its own Lua effects drawn with render.DrawBeam / DrawQuadEasy, its bomb is drawn by ENT:Draw
  and leaves a util.SpriteTrail, its models are HL2's (w_smg1, c_smg1, a suitcase) from Garry's Mod's own packs.
  Now: Garry's Mod's other libraries answer with do-nothing functions; FireBullets runs a TracerName that's an addon's
  effect (Start, Origin, Entity, Attachment) and the weapon's DoImpactEffect; effects' Render and entities' Draw run
  each frame as the client (a Draw that never calls DrawModel hides the model); render.SetMaterial/DrawBeam/
  DrawSprite/DrawQuadEasy/DrawQuad/StartBeam, util.SpriteTrail, env_explosion's Explode, SetKeyValue are real.
- **Drawn here** (Gmod/GmodDraw.cs): one mesh a texture a frame (Graphics.DrawMesh, Hidden/Delirium/Fx, the vmt's
  $additive), the addon's textures (.vmt -> $basetexture's .vtf via the new dvtf_decode, or .png); the HUD (surface.*,
  draw.*: rects, lines, textured rects, text) in screen pixels under the hero's buttons: M9K's sniper scopes draw
  their scope/gdcw_* overlays; a weapon that draws its own crosshair hides the dot.
- **Addons**: unpacked with their materials now (not materials/models/: those stay in the .gma with the model). Looked
  for in the same folders as maps and player models (the GMod folder, the files folder, the mods folder, the app's
  folder), every subfolder however deep, a folder that can't be read passed over; read again when RefreshFiles finds
  the set changed (a folder picked, Refresh, a new addon). A model in no addon is looked for in Garry's Mod's own
  packs and loose folders under those folders (and the GarrysMod install above an addons folder on a PC).
- **The look in his hand**: the view model's gun (native: "!v:" before the muzzle name) with its arms and hands left
  out (triangles whose heaviest bone is an arm's, hand/arm/glove/sleeve materials), its long axis snapped to the
  model's nearest axis (view models are made along them), the grip its right hand bone (or the middle of what hangs
  below the bore in its back half); the world model when there's none. Checked: M9K AK-47 (CS:S arms), TFA MP5, Desert
  Eagle, Glock: level, no arms.
- **Controls**: Models is Mods, with a third tab, Weapons: the addons' weapons with their spawn-menu icons
  (materials/entities/<class>.png) and names, Take it. The hero's Aim button with a GMod weapon toggles its right button
  held (sights, scopes); TFA's sights set to hold. Interact > Weapon just says where they are.
- **Fix (27 Dec, night)**: the GMod library never loaded on a device: Resources.Load("Gmod/gmod") for
  Resources/Gmod/gmod.lua.txt, whose resource name is "gmod.lua" (Unity drops only ".txt"). The tests read the file
  itself, so they never saw it. Now "Gmod/gmod.lua".

## GMod weapons, round 3: sound loops, shots from him, beams, Alt, the Kamehameha addon, first person (27 Dec 2026)
- **Loops**: CreateSound's ChangeVolume(0) left it going, silent (it was stopped and restarted from its start, so
  the Nyan Gun's song only ever played its beginning); a .wav's smpl loop is honoured (the start once, then the loop
  part: a streamed clip read on the audio thread).
- **Where shots come from**: Lua's shoot position is his eyes (head), aimed at what the camera's centre is on (it
  was the camera's ray, above and behind him); tracers start at the gun's muzzle.
- **Beams**: Source's beams and trails put the texture across their width (v along): the Nyan rainbow is a rainbow;
  textures repeat. render.StartBeam strips taper point to point; mesh.Begin/End (triangles, quads, strips,
  polygons), render.SetColorModulation/SetBlend and the other render state calls.
- **Alt**: one button, the right mouse button held while your finger's on it (what the weapon does with it is its
  own: sights, a scope, a teleport); TFA's sights toggle on a tap.
- **AzureWave Kamehameha** (the user's addon): PostDrawTranslucentRenderables / PostPlayerDraw and the other draw
  hooks run each frame as the client (its aura, charge, beam, scars draw), RecipientFilter, NW2 vars, icons from
  .vmt/.vtf. His bones as ValveBiped's (Gmod/GmodBones.cs): GetBoneMatrix/SetBoneMatrix in a BuildBonePositions
  callback and ManipulateBone* pose him (each bone's frame: forward to the next joint, an arm's elbow bending to its
  right), after his animation. A Move hook that moves him (its flight) moves him: SetOrigin/SetVelocity on his
  mover, his gravity off while it does; SetPos / SetVelocity on the player move him; WASD, jump, duck, walk keys.
- **First person** with a GMod weapon (on by default, Mods > Weapons): the camera at his eyes, his head hidden, his
  arms in the aim pose with the gun in front.
- **Mods > Weapons** shows each weapon's first Lua errors, and a weapon base that isn't in your addons.

## GMod weapons, round 4: the lag, third person, GMod's walking, the addon's arm animations (28 Dec 2026)
- **The lag** (AzureWave's Kamehameha craters): render.* and mesh.* are queued in Lua and handed over once a frame
  (H.drawq: op, material, numbers; GmodDraw.cs's GwDrawQueue) instead of a call each; mesh vertices are kept flat.
  The draw hooks (PostDrawTranslucentRenderables...) run in __gmod_draw, timed: when they take over 5 ms they run
  every second or third frame and their last drawing is drawn again between. azwave_detail defaults to 1. In the
  test the Kamehameha's frames cost half what they did; the craters' own Lua (hundreds of vertices each, up to 8)
  is still the heavy part.
- **Third person**: a GMod weapon was always raised (heroAim on); now he raises it while you fire or hold Alt and
  1.2 s after, and otherwise walks and turns as with any weapon.
- **First person walking as Garry's Mod's** (GwSourceMove): 200 units a second, 400 with Sprint, Source's
  acceleration (10) and friction (8, stopping at 100), 30 units of air control, a jump of 200 units a second from
  standing, no ledge climbing; he faces where you look and strafes. The camera sits over his feet at his eyes'
  height (smoothed, no head bob).
- **The addon's arm animations on his arms** (Gmod/GmodViewArms.cs, native viewanim.rs's dvm_pose with
  delirium-anim's .mdl reader): the view model's sequence the weapon last played (SendWeaponAnim: draw, idle,
  fire, reload; idles loop, the others end on the idle) is sampled each frame, its arm bones found by name
  (ValveBiped's, or the rig's own: r-upperarm, Bip01 L Forearm, v_weapon.Right_Arm, a wrist as the forearm's
  child), placed at his eyes as GMod draws a view model, and his upper arms and forearms turned along them, so his
  own hands move as the addon's do. Checked: the Desert Eagle's and MP5's fire and reload move both hands; a view
  model whose arms are unnamed bones (Bone04...: M9K's AK-47) keeps the aim pose.

## GMod weapons, round 5: only the hands and the gun, Fire without Alt, addons drawn as Garry's Mod draws them (28 Dec 2026)
User: in first person he saw the whole body, the arms didn't turn right; wants only hands as in GMod with the arm and
finger animations, Fire without holding Alt (no zoom), a white dot always, and everything his mods do in GMod.
- **View model** (GmodView.cs, native vmodel.rs / dvm_*): the addon's own animated gun, all of its bones, body groups,
  skins, layers, transitions, attachments and events, skinned on the graphics card, in its own lens (ViewModelFOV, the
  first tenth of the depth). Placed in Lua (gmod_view.lua.txt): Source's bob and sway, GetViewModelPosition,
  CalcViewModelView, CalcView, TranslateFOV, ViewPunch as a spring. GmodViewArms.cs and dvm_pose are gone.
- **Hands** (GmodHands.cs): the hero's own arms cut out of his skin once (triangles half on arm bones), each bone put on
  its ValveBiped one: palm to palm, fingers found by the hand's child chains (names not needed), forearm twist spread.
  The capsule mannequin gets a jointed pair made in code. His body is ShadowsOnly in first person.
- A view model that isn't in the addon (HL2's c_shotgun): the game's gun in the same hands, posed by code; put
  garrysmod_*.vpk / hl2_*.vpk in the GMod folder and the real one is used.
- **Fire** needs no aiming with a GMod weapon, its finger also turns the view; a white dot always; no camera zoom of the
  sandbox's; Reload is held as long as the finger is (Red Moon inspects, Shotgun Reality opens its wheel); a small button
  for each KEY_ the addon's files name (Red Moon: G).
- **Drawing** (GmodRender.cs, GmodMaterials.cs, gmod_draw.lua.txt): .vmt read as Source does (phong, rim, self-illum,
  detail, refract, proxies and matproxy.Add), animated .vtf, render targets, stencil, blend/depth/colour overrides, cam.*,
  mesh/IMesh, text, DrawColorModify and the rest, each hook in a command buffer at its moment; particles with the addon's
  own sprites; the map's materials can be painted (world:GetMaterials). Models' files are read out of the .gma as needed.
- Vector/Angle/VMatrix are C# (GmodMath.cs); MoonSharp's Table is an array + ordered hash; f()(x) works on tuples.
- Tested in tools/gmod-test (the real C#, Lua and native code; stand-ins for Unity): all 30 of the user's weapons drawn,
  fired, reloaded, aimed and sprinted with no Lua errors, pictures looked at. Not tried on a phone yet.
- Need more addons: Yamato wants the TFA base, King Crimson wants BA2 (Bizarre Adventures 2). Shotgun Reality's worlds are
  heavy Lua (10-20 ms a frame on this PC): cl_sr_quality defaults to 1 and the addon lowers it itself.

## GMod weapons, round 6: a stand-in for missing bases, the bullet's camera for addons, automatics' sounds (28 Dec 2026)
- Asked: a new addon (RTBR sniper rifle) had a model but no hands, sound or reload; Max Payne's bullet camera and slow
  motion for addons too, with the addon's own bullet if it has one; one tap of Cry of Fear's automatics sounded a burst.
- **Missing bases** (Resources/Gmod/gmod_base.lua.txt): the sniper's base (weapon_rtbr_base) is another addon. Any base that
  isn't here now gets a stand-in: it reads damage, rate, spread, sounds, clip, reload times and sights under the names RTBR,
  TFA, ArcCW, ARC9, CW 2.0 and M9K use, and shoots, reloads (whole or a shell at a time), aims, swings. Methods the weapon
  calls of its base that nobody has are made to do nothing (found by reading its file). `TFA.Enum...` answers while the
  weapon's file is read. With the real base's addon there, that's used. Yamato (TFA) loads without errors now, but its
  fight is in TFA's own code: it still needs that addon.
- **Bullet camera** (Gmod/GmodKillCam.cs, FxKillCam.cs): FireBullets at a man goes to KcTake; the hit, the damage and the
  Lua's Callback wait till it lands (a shotgun's pellets together). An addon's own tracer effect flies instead of our bullet:
  the fields of the effect that hold its far end are moved with the bullet; if it draws nothing, ours is drawn. In plain
  slow motion the same end flies by itself. A thrown entity that's going to hit a man is followed as it is, time slowed so
  the ride lasts 1-2 s. No scope or HUD over that camera; the trigger's let go while it's on.
- **Sounds**: EmitSound keeps its voice by entity, file and channel: StopSound stops it, a new one on the same channel takes
  its place, a .wav with a loop (smpl or cue chunk) loops till stopped, in slow motion as slow as the shots. Cry of Fear's MP5,
  MP9 and FAMAS play a loop and a tail that starts with a shot: the loop's cut before its second shot when the trigger's up,
  the tail goes on from after its own shot (GwGunLoop). HL2's own sounds that aren't on a phone: one of the game's guns.
- "Modulate" materials ($mod2x: the sniper's scope) multiply what's behind them; SCREENFADE was missing.
- Checked in tools/gmod-test (all weapons of his addons, the camera frame by frame), not on a phone. The real Nyan Gun
  wasn't at hand: tested with an own rainbow tracer (tools/gmod-test/kctest).

## The lag once somebody's shot; what a frame costs, on the phone; a resolution that holds the frame rate (28 Dec 2026)
- The user's two recordings (iPhone 15 Pro, cap 60 and 120): 60 FPS held exactly till the first bullet landed, 36 half a second
  later, 40-47 after with a wounded man on the screen, 30 close to him, 50-54 with nobody wounded near. No GMod weapon in it.
- Delirium/Gore (a man's material once he's hit) did all its work at every pixel of him: up to 40 holes with noise in each,
  the blood's five noises whether there was blood or not, the back faces' whole look before most were thrown away; and
  `addshadow` did the same again for each shadow cascade and for the depth texture. Now the shadow and depth passes draw
  only his shape; the holes are looked at only inside a box round them, each only near it; blood only where there is some; a
  back face is decided on first. The same picture: old and new compared on 6000 random points, 0 differ.
- FxDropLanded and PoolsUpdate asked Unity for the place of each of 160 marks for each drop: the place is kept (MarkInfo.At).
- Perf.cs: Show FPS also shows CPU and GPU ms (FrameTimingManager, enableFrameTimingStats on), the resolution, and the three
  slowest parts. "Hold the frame rate" (Settings, on): the 3D view steps down by 10% (to 70% of the picked resolution) when
  the graphics chip is over the budget, back up when there's room; the cap itself is never touched.
- Not measured on a phone yet: which part of the 60 -> 36 was the shader is a reading of the code and of when it happens.
