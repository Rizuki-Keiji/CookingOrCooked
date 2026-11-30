# Update: visible doneness, pan-collision fix, physical flipping, hands in liquid, wet-lens view

Unzip over the project (overwrite). Not compiled or play-tested here: open Unity and check the Console first.

New: FoodDoneness.cs, PanFlip.cs, HandFluidInteraction.cs, LensWetness.cs, LiquidSplash.cs,
Resources/Shaders/CookingLensWet.shader. Changed: FoodDrop, FluidBody, LiquidStream, CookingItem, CookingManager, GestureTask.

## Visible doneness
- Raw egg in the pan: the white goes from glossy grey-clear to opaque matte white as it cooks, the yolk firms and
  goes paler. Droplets over the hottest zones set first. Past the green window it browns, then turns black.
- Beaten egg (omelette) sets opaque from runny, then browns.
- Solid food (fried egg, omelette) gets a browning layer: the side touching the pan browns, edges first (crispy lace),
  then chars. Leave cooked food on a hot pan (above ~140 C) and it keeps browning and burns on its own.
  Tune on the Food object: FoodDoneness > Auto Brown Temp / Auto Burn Seconds.

## Plating: food no longer passes through the pan side
- Before, the falling food ignored ALL pan colliders. Now it only ignores the ones it overlaps at the moment it leaves
  and switches each back on once clear. A guard also undoes any step that crosses the pan wall or floor.
- If a piece comes to rest back inside the pan, it is caught and keeps sliding with the pan (not counted as dropped).

## Physical flipping
- Flick the pan up and stop it sharply. When the pan decelerates faster than gravity the food actually lifts off,
  keeps the pan's velocity, gets spin from the wrist flick and the lip, and flies as a rigid body.
- Lands in the pan = caught (flipped if it turned over; the browned side then faces up and the other side starts browning).
  Lands outside = it stays where it fell and the pan is empty (a mistake in missions).
- Tune on the pan: PanFlip > Min Up Speed, Lift Margin, Lip Spin.

## Hands touch liquids (tracked hands)
- Dip fingers/palm into water, oil, beaten egg: the surface piles up in front of your hand and sloshes, with sound.
- Slap or flick fast at the surface: liquid splashes out as drops (they can hit your face).
- Raw-egg droplets are pushed/dragged; spilled puddles on the counter smear along when you sweep through them.
- A pour stream or the tap stops on your hand and splashes off it.

## Wet "glasses" instead of the grey view
- Liquid reaching your head (stream, tap, splashes, droplets) no longer draws in front of your eyes. It becomes drops on a
  see-through lens: tinted with the liquid colour, refracting and slightly blurring what's behind, running down and drying.
- Full VR: uses the URP Opaque Texture (switched on automatically at runtime; costs some GPU on Quest).
- Passthrough MR: the camera feed can't be read or blurred by the app, so drops show as a faint tinted, refracting film
  with highlights; virtual objects are not blurred in this mode.
- Tune on the LensWetness object (head radius, dry time, blur, max opacity).
