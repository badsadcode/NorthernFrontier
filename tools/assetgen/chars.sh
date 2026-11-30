#!/usr/bin/env bash
# Northern Frontier people, generated with BadCharacters (unmodified sibling checkout).
#   BADCHARS=/path/to/BadCharacters ./chars.sh <outDir>
# Bodies ship without animations; one shared clip library (anims.glb) drives all of them,
# since every BadCharacters rig uses the same bone names and identity rest rotations.
set -e
BC=${BADCHARS:-../../../refs/BadCharacters}; OUT=$(realpath -m ${1:-../../assets/characters}); HERE=$(cd "$(dirname "$0")" && pwd)
CLIPS=Idle,Walk,Run,Sprint,Jump,Fall,FallLand,Crouch,CrouchWalk,WalkBackward,StrafeLeft,StrafeRight,RifleAim,RifleReady,BowShoot,\
SitGround,SitIdle,Sleep,Talk,CrossArms,Listen,HandsInPockets,IdleTired,WarmHands,AxeChop,FishCast,FishIdle,FishReel,SearchLow,StirPot,\
BandageArm,Drink,Eat,DeathForward,DeathBackward,DeathCrumple,HitTorsoFront,HitTorsoBack,Surrender,SurrenderKneelIdle,Swim,Point,Wave,\
CatchBreath,LeanWall,Craft,ShovelDig,Hammer,CarryBagWalk,WalkInjured,Stretch,Yawn,CheckWatch,ScratchHead,Shrug
cd "$BC"
npx tsx tools/cli.ts batch --count 1 --seed 3 --out "$OUT/_anim" --style realistic --faction-file "$HERE/factions/hunters.badfaction.json" --clips $CLIPS
mv "$OUT/_anim/"*.glb "$OUT/anims.glb"; rm -rf "$OUT/_anim"
n=0
for f in hunters:14 villagers:16 workers:8 militia:8 jackals:14 mercs:6; do
  id=${f%%:*}; c=${f##*:}
  npx tsx tools/cli.ts batch --count $c --seed $((11 + n * 1000)) --out "$OUT/$id" --style realistic --faction-file "$HERE/factions/$id.badfaction.json" --no-anims
  n=$((n+1))
done
