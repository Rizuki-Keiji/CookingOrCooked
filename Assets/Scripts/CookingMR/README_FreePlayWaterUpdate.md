# Update: Free Play, dish stays, real pouring, sink & tap

Unzip over the project (overwrite). New files: LiquidStream.cs, KitchenSink.cs. Changed: FluidBody, CookingManager, GestureTask,
MissionManager, MissionDefinition, ResultOverlay, SpawnMenu, KitchenAnchor, DefaultCookingContent, ItemDefinition.
Not compiled or play-tested here: open Unity, check the Console first.

## Free Play
- A "Free Play" entry is added at the end of the mission list at runtime (a copy of the last Mission_ button). Editor: Y key.
- Every item and every recipe, no timer, no steps, no time penalties. Spawn menu has pages (< > buttons, PageUp/PageDown).
- Spawn menu bottom: "Clear Table" and "End Free Play". Ending keeps the food on the table.
- Own version: make a Mission Definition, tick "Free Play", drag it into MissionManager > Free Play Override.
- MissionManager > Add Free Play Button turns the menu entry off.

## The dish stays
- When a mission ends (success or fail) nothing is removed. The result screen has Retry (clears the table), Free Play
  (keeps the dish and lets you keep cooking with it) and Close (leaves it there). Starting any mission clears the table.

## Real pouring (water, oil, beaten egg, rice water)
- Liquid is a volume now (raw egg with the yolk still uses droplets). Tip a container: it pours over the LOWEST point of the
  rim only once the surface reaches it, faster the further you tip (weir flow), as one continuous stream on a real falling arc
  that thins as it speeds up.
- Lands inside another container = that container fills (its level rises; overfill runs over the rim).
  Lands on the counter/board = a puddle grows there. Lands in the sink or the Saringan = drains away.
- Liquid weight counts in the container mass (1 L = 1 kg).
- A soft continuous pour sound; its pitch rises as the glass/pot you're filling gets fuller.
- Recipe "Pour" steps (Tilt) now only progress while the stream actually lands in the target, and finish once most of it is in.

## Sink (wastafel) and getting water
- Built in code on the counter (KitchenAnchor > Add Sink / Sink Local Position, default 0.5 m right of centre).
- Touch the "Keran" button on the faucet (editor: F) to open/close the tap. The valve ramps open/closed.
- Hold ANY container under the stream: Gelas (new), Cup, Pot, or the rice pot directly.
- Filling turns the item into its filled version in place (it stays in your hand):
  cup -> Cup of Water (45%), glass -> Gelas Air (45%), pot -> Pot of Water (35%),
  pot_rice -> Beras + Air (30%, counts as "Pour water"), washed_rice -> Beras + Air siap masak (30%).
  Rules: DefaultCookingContent.LiquidRules(). Pouring a container empty turns it back into the empty item.
- Mission 2 can now be done either way: rice pot straight under the tap, or fill a Gelas and pour it into the pot.
