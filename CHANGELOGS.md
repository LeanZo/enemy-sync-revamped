# Changelog

## 1.0.5 (2026-12-22)

For game version 1.1.33404. Every player needs to update.

### Fixed

- After being downed by the sand worms in the Sands of Karak and revived, the camera stayed stuck in that place until you left the room. The void tendrils in the Abyss did the same, and the Swamp Barnacle could leave the camera looking up.
- Some hazards stopped working for you after they downed you, until you entered the room again: the grinders in the Understore, the void tendrils in the Abyss, some cogs, and the spikes at the end of the Coral Tower.
- The Swamp Barnacle stayed stuck in its last bite after it downed you. Now it lets go.
- Falling on spikes right after an enemy's hit downed you mixed up the cocoon with the game's own return from the spikes. Now the cocoon appears when that return is finished.
- Salt water that downed you downed you again right after every revive. Salt and cold are now cleared while you are a cocoon.
- In water with a deadly current, the cocoon and the game's own return from the current worked against each other. Now the cocoon waits for the current.
- When the Blue Angel's grab would have killed you, the boss stayed stuck and the fight could not go on. Now it ends its grab, you become a cocoon, and the fight continues with your teammate.

## 1.0.4 (2026-12-19)

For game version 1.1.33404, the update with the free DLC. Every player needs to update.

### Fixed

- Holding TAB to give up while downed did nothing: the percentage filled up, but you did not die. The game update had changed the game's functions the addon uses to end your life.
- After being revived from a cocoon, Hornet could float with no ground under her, rise with jump and sink with the cloak, and fall through the whole map. Being revived now puts Hornet's body back to normal, the same way the game does when it brings her back after spikes or a fall.
- Enemies run by another player's game could hurt you with some new scripted hits from the update.
- Since the update, many grabs block the grabbed player's doors. When a teammate was grabbed, your doors could be blocked too, and could stay blocked until you left the room some other way.
- A teammate being grabbed could cancel your heal or your attack.
- Some new boss moves that happened to a teammate also reached you: being knocked back off a boss's shield, becoming invincible or unable to take damage for a while, and a special look for your next death.
- Some attacks go through shields and invincible phases since the update. When such an attack hit an enemy run by another player's game, the enemy took no damage there, and its health jumped back on your screen.
- Your teammates' hits on enemies your game runs charged your new Deep Pearl. They also filled your Hunter crest meter and gave you Reaper silk bundles.
- Resting at a bench brought some dead enemies back only for you, while teammates still saw them dead. With a teammate in the room, those enemies now stay dead for everyone.
- The addon's check for whether a hit would down you knows the new ways the game reduces or blocks damage (such as the Deep Pearl).

## 1.0.3 (2026-12-07)

Every player needs to update. Version 1.0.3 does not work together with older versions.

### Changed

- Bosses now really take turns chasing the players near them. A turn lasts a random 12 to 30 seconds, and 1 time in 4 the boss stays on the same player for another turn. Before, a boss usually chased one player for the whole fight and only switched when that player went down. A turn does not end while the chased player is grabbed or stunned.

### Fixed

- In the Phantom fight, the player the boss was not chasing could stop being able to hurt it, while it could still hurt them. Other bosses that check their phase the same way had the same problem.
- The Fractured Mask did not save you when a teammate was in the room: you became a cocoon instead. Now the mask breaks and saves you, as in single player. Being revived from a cocoon does not repair it. Resting at a bench or dying does.
- When a Muckroach grabbed one player, another player could be pulled to the grab, or thrown and left stuck in the air. A player held by a grab is also let go if the enemy holding them is taken over by another player's game.
- The Roachkeeper ignored other players' hits while the player it chased stood on a platform below it. A few other enemies that ignore nail hits from below had the same problem.
- The Mist linked its rooms differently for each player, even with RandomSync on. Players who come into a Mist room the same way now get the same doors, so they can walk it together. Other room layouts picked by luck (such as which cages, pillars and traps a room shows) are now also the same for everyone.
- After being revived from a cocoon, Hornet could stay invisible for a few seconds.
- A minion killed just as its boss changed hands could come back on one player's screen.
- On a bad connection, a boss could briefly go back to the previous player right after changing hands.
- On a bad connection, a teammate's tool could be shown short of where it really landed.

## 1.0.2 (2026-12-04)

Every player needs to update. Version 1.0.2 does not work together with older versions.

### Added

- Tools are shown to everyone: thrown pins, bombs and their explosions, traps, gas clouds, tools that stay in Hornet's hands (such as Delver's Drill) and more, including the poisoned look from the Pollip Pouch. Before, only the player who used the tool saw it.
- Everyone hears the sounds of your tools.
- Poison and other lasting effects on enemies are shown to everyone.

### Fixed

- In a busy fight, a player's game could lose its connection and leave the enemies frozen for everyone. The addon now sends less at once, which avoids the most likely cause.
- If a player's game freezes or stops answering during a fight, a teammate's game takes over the enemies after a few seconds and the fight goes on.
- Needle and tool upgrades of a player did not always count when another player's game ran the enemy.
- Damage from gas was sometimes lost.
- The Skull Tyrant could attack Bone Bottom in one player's game and not in the other's, because each game rolled this by luck. Now he comes for everyone who can still fight him there.
- Some rooms pick their enemies by luck, so players could meet different enemies in the same room. Now everyone gets the same ones.

## 1.0.1 (2026-12-03)

Every player needs to update. Version 1.0.1 does not work together with 1.0.0.

### Fixed

- Strong attacks that deal double damage (for example Splinterbark's twist or Phacia's explosion) hurt every player in the room when they hit one. Now only players the attack touches are hurt.
- Some grabs, pulls, stuns and money thefts also reached players who were not caught.
- The flash, sound and particles of a hit were sometimes only shown to the player who hit. Everyone sees them now.
- When one player bounced on a balloon, every player in the room was bounced. The same happened with bounce pods, and with the push back from hitting levers and other objects.

## 1.0.0 (2026-11-30)

First release of Enemy Sync Revamped, a fork of [BasicEnemySync](https://thunderstore.io/c/hollow-knight-silksong/p/Brothergaming52/BasicEnemySync/) 1.0.1 by Brothergaming52. The way enemies are synced was rebuilt. It does not work together with BasicEnemySync: every player needs Enemy Sync Revamped.

### Fixed, compared to BasicEnemySync 1.0.1

- Bosses and enemies killed by one player vanished for the others without their death animation, reward or arena door, leaving players stuck. Every player's game now runs the enemy's real death.
- Arena and gauntlet enemies sometimes never appeared after their intro, so the arena never finished.
- Enemies disappeared although nobody had killed them, for example after resting at a bench and coming back.
- Enemies flew away, up out of the map or out of arenas, mostly when players entered a room together. Entering one by one is no longer needed.
- Enemies could stay invisible or impossible to hit on one player's screen.
- Boss minions (for example Moss Mother's) could be missing on one screen, hit a player while invisible, or ignore a teammate's hits.
- Bosses could freeze for everyone after the player running them paused, went down, left or disconnected.
- A boss's grab, roar or control lock aimed at one player could also catch other players.
- Hits, deaths and health updates were lost when several happened close together.
- After a revive, the health display could show more masks than the player really had.
- Players could stay visible as cocoons on other screens after a team wipe.

### Added

- Enemies make the same random choices on every screen (attacks, falling rocks, number of minions). Host setting `RandomSync`.
- Summoned and spawned enemies are shared, including for players who arrive mid-fight.
- When the player running an enemy can no longer fight it, a nearby teammate takes over without the fight resetting.
- Hitting a cocoon gives feedback: it squashes, flashes, shakes and makes a sound, and bursts open on revive.
- Hazards move a cocoon back to safe ground. Revived players get 2 seconds of protection.
- Host settings for enemy health scaling, cocoon health, revive health, boss target switching and random sync.
- Automated tests, including simulations of several players on a bad connection.
