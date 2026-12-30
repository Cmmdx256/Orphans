# Orphans 0.13.7

**English** · [Türkçe](TEST-NOTLARI.md)

What was tested in each version, how, and what was not. The newest version comes first.

## 0.13.7 (30 December 2026): game-over scenes with Grandpa, Granny's gestures and glowing eyes

- 300 automatic checks passed. New ones: the four scenes play the same at every frame rate, no movement is broken off, Granny's gestures, Grandpa always puts his glasses on beside the last words and at another moment each time, the butt of the rifle comes down right before the eyes, hands and rifle stay out of the body.
- The four game-over scenes were filmed frame by frame in the game and looked at: stairs and cellar, guillotine, garage, attic. Some scenes were also tried in the Halloween, Christmas and Nightmare themes, on 4:3 and 21:9 screens, on Practice and with Grandpa switched off.
- In the stairs scene Grandpa points the barrels at the player, turns the rifle round and brings the butt down on their head. The metal sound plays when the butt arrives.
- A room with a host and two guests was lost. Every screen showed its own scene to the end, and the line with the result came after it. A guest and the host each left the room while a scene was running.
- Grandpa's eyes were tried in the house: white while he walks about, red while he hunts, dark while he is unconscious. They were seen on a guest's screen as well.
- On the title screen Granny's gestures and Grandpa's glasses were watched together.
- The pictures of Granny and Grandpa covered both ends of the English words "Game Over". This was fixed and looked at on 16:9 and 4:3 screens.
- The artificial breath in moments of fright sounded like wind and was removed. Only the heartbeat is left. A recording was measured and has no hiss any more.
- The escapes through the tunnel, by car and through the door were filmed again.
- A second AI (Astra) watched videos of the scenes with sound three times. A face left in the dark, sudden light, hard camera turns and a jump of the left hand at the rifle butt were fixed after its findings.
- Not tested: two separate computers.

## 0.13.6, second build (30 December 2026): metal sound for Grandpa's bullet

- 293 automatic checks passed. They now cover that the sound plays when the arm arrives in a blow and when the bullet arrives in a shot.
- Grandpa's rifle was tried in single player and in a room of three. The host, the first guest and the second guest were shot one after the other. On every screen the metal sound played once, as the player who was hit began to fall.
- The metal sound was searched for in the recordings and lies at most 60 ms from the mark of the hit. In single player it starts together with the bang and can still be heard after it.
- The metal sound did not play for a shot that missed. In Grandpa's blow at close range it played at its old time, when the arm arrives.
- The sounds were checked by measuring, not by ear. Not tested: two separate computers.

## 0.13.6 (30 December 2026): guests in the tunnel, dying one at a time, the sound of contact and the black screen

- 292 automatic checks passed. Grandpa's blow while crawling was added to them: when the sound plays, the hand is in front of the player and below the table.
- The "crash" in the video was found: a second blow while the day was ending switched the player's camera off for good. The game kept running but the screen was black. The same case was tried with two blows 6 and 11 seconds apart. The next morning the picture came back and the player walked. Five days in a row were tried as well.
- Players walking through each other was measured with two and three people in an open room, inside the tunnel and at its mouth. The host went through the guests, and the guests through the host and each other. A waiting player did not move.
- In the tunnel and under tables, Granny and Grandpa were sent from both ends at two and three players. Each blow killed one player only, with 2.4 to 5 seconds between blows. Both host and guest were tried as the first and as the later victim.
- At most 60 ms were measured between the metal sound and the frame of contact. This was tried for Granny and Grandpa, standing and crawling, on the victim's screen and on the watchers'.
- Blows under a table were pictured from the side. Granny first bends down and then goes in, and her bat stays between table and floor. The player stays under the table and stands up the next day.
- In repeated chases through the tunnel and under tables Granny caught the player more than 45 times and Grandpa 11 times. Neither gave up after seeing the player. In a few runs where the player hid without ever being seen, they kept walking about.
- A player sitting right in the mouth was caught in single player and in a room, as guest and as host. With the old code Granny waited thirty seconds in front of them and left.
- A guest was removed from the room while being hit and while being chased in the tunnel. The enemy turned to the other player or went back to searching. When the host left, the guest got the message that the room was closed.
- The ending scenes, picking up and dropping items in a room, ben OE chasing a player with an item, and the Halloween and Nightmare themes were tried again.
- A second AI (Astra) tested part of the game, looked at the pictures and listened to the sounds: the opening, menus, character, bed, coffin, doors, Granny's blows, walking through each other in a room, and sound on three screens. It found that the percent sign in the volume setting was shown as a question mark, which was fixed. Its credit ran out, so Grandpa, the endings, the days and leaving the room were checked by Claude alone.
- Not tested: two separate computers.

## 0.13.5, third build (29 December 2026, night): Grandpa's blow, the return in the morning, the rifle and the sound of contact

- 287 automatic checks passed. They now cover the choice of the morning place, the step into a blow and sliding feet.
- With the old code the player could get 4.2 m away once Grandpa began his blow, the hold came late, and 12 to 25 percent of the blows missed at random. With the new code the player was held in the same frame on every difficulty, with rifle, crowbar and bare hand, and did not move at all. It was also tried while running away, passing sideways and turning.
- The same blow was tried in a room on a guest, on the host and with three players. Granny's blow was tried on a guest in a room as well.
- After a death ben OE always started from the same spot in the dark and Grandpa always from the farthest one, and both walked for ten seconds before the player was up. With the new code both vanished as the day ended, came once the player was up and started away from their previous places. This was tried in single player and in rooms of two and three. On the second day Grandpa hunted and hit again.
- Grandpa's rifle and the game's own shotgun were thrown from the same place. Their falls were measured frame by frame and followed the same path. The player pushed both by walking. A guest pushed, picked up, dropped and fired it too.
- With the rifle in hand, the tunnel, the space under a bed, a coffin and the car were entered, and the rifle was still in hand afterwards. It was dropped inside the tunnel and the other player picked it up there. When the player holding the rifle left the room, it stayed on the floor.
- The shots were recorded and compared: both guns sound the same in the player's hand. When Grandpa fires, the shot is twenty percent quieter, because it clipped when it overlapped with the scream.
- The metal pipe was recorded in single player and in a room, for Granny and for Grandpa. At most 61 ms were measured to the frame of contact. It does not play when somebody is shot.
- A guest chased in the tunnel was caught while the day changed: everybody started the next day normally. When a chased guest lost the connection in the tunnel, Grandpa came out at the other end, looked around and went back to walking about.
- Normal Granny was knocked out in a room while hitting a guest and stayed where she fell. The guest was still caught by that blow, as in the game itself.
- The recordings were also shown to a second AI (Astra) as video and sound. The sliding feet it found were fixed: after a blow Grandpa takes a step instead of dragging his feet. Clipping in the shot went down from 570 samples to 37.
- When one player dies in a room and the others live, the day does not change, so Grandpa and ben OE stay where they are. This rule is intended.
- Not tested: two separate computers.

## 0.13.5, second build (29 December 2026): the chase, the teddy bear, music and opening sounds

- 282 automatic checks passed. They now cover Grandpa's clever memory, searching on after leaving the tunnel late, and the opening sound following the strokes.
- Granny going blind was reproduced with the old code: after losing the player at the mouth of a tunnel she stayed "hunting but not following" and saw nobody any more. In the same trial with the new code she lost the player, went back to normal and chased again once she saw them.
- Clever Granny and Clever Grandpa followed the player into the cellar end of the tunnel, came out at the garden end and kept chasing there.
- The teddy bear was taken in single player, by the host and by a guest, and both of them came for the carrier every time. When the carrier was caught, Granny did not go to the other player.
- The level of the chase music was measured: it was silent at most 4.5 seconds after the hunt ended. In a room it played only for the hunted player.
- Normal Granny and normal Grandpa were tried separately: they chased, searched after losing somebody, both came for the bear and did not enter the tunnel.
- Granny was frozen during a chase and inside the tunnel. In the tunnel she stayed bent down, the ice broke there, and she saw the player again when she was back.
- Eight long runs were played with a player who walks about on their own and escapes through the tunnel. There was no hunt without a pursuit, no music for nothing and no Granny who did not see somebody in front of her.
- The opening was pictured frame by frame and its picture did not change. Its sound was recorded and measured, not listened to.
- Not tested: two separate computers, a lost connection or a change of day while a guest is chased in the tunnel, normal Granny being shot during a chase.

## 0.13.5: bug list, Grandpa's AI, ending scenes and opening

- 282 automatic checks passed. Grandpa's four figures and all his voice lines are read from inside the plugin, and the tests read them from there as well.
- ben OE, Grandpa and the other things the mod adds were visible from under a bed. A player who died under a bed did not return to it with R. Things added by the mod did not disappear after a death.
- Grandpa's rifle used the game's own item physics and sound when falling. A bed, a coffin and the car were entered with the rifle, and it was in hand again afterwards. A rifle dropped into a cupboard and a drawer did not vanish.
- Walking into ben OE was tried at 160 frames per second. With the old code the player lifted off within four seconds and died with the sound of a fall. With the new code nobody lifted off in forty seconds. The same was tried with a guest in a room.
- Grandpa and Granny followed the player into the tunnel. Grandpa caught a guest and the host standing inside the tunnel, one after the other.
- Grandpa was knocked out by a bomb, a Christmas bomb, the freeze trap and a snowball, and went straight for the player who took the teddy bear. The time he is gone was shown on the screen, and he did not return before it ended. His rifle stayed where he dropped it, and he walked there to pick it up.
- When Grandpa hit from close by, the camera of the host, the guest and the single player locked onto him.
- The spiders caught a guest who was left alone. The guest opened the lid at the garden end of the tunnel and it opened for the host too. Host and guest put down parts of the shotgun at the same time, and the gun appeared for both.
- An exploded petrol can burned on both sides and was gone on both sides the next day.
- After the game had started, the character and room rules pages were not shown in the settings.
- Eight ending scenes were run in the game. In every one it was measured that Grandpa's body stays out of floor, walls and furniture.
- The opening was pictured frame by frame in windows of 1280x720, 1024x768 and 1720x720, and its sound was recorded and measured. Both names were fully visible at every size and stayed together for three seconds. The menu opened at the game's own time.
- Two lines of text overlapped for a player with an item beside the car. This was fixed and checked in a picture.
- The game tests ran on one computer, in a separate copy of the game, on a hidden desktop and muted. Sounds were recorded and measured, not listened to.
- Not tested: two separate computers, two Steam accounts, 12 real players, a relay on the internet, a real microphone. Not seen in the game either: a change of day while Grandpa is in the passage, a tunnel chase through a spectator's eyes, the car escape in all four themes.
- Known behaviour: for 30 seconds after a hit ben OE chases nobody, but he still hits somebody with an item who touches him.

## 0.13.4: Grandpa's rifle, his collapse and the tunnel

- 268 automatic checks passed.
- The rifle was tried by the host and by a guest: the E mark and the name in the middle, the game's own line for dropping, picking up, firing, loading with shells from the house and its animation, dropping. The sound of the fall played for the host and for the guest.
- Grandpa was shot with the shotgun, fell backwards and lay on the floor. The crossbow and the car use the same fall and were not tried separately in this version.
- Clever Granny backed out from under the dining table, stood up and did not hit the player behind her meanwhile.
- Clever Granny and Clever Grandpa went from the garden to the cellar through the opened tunnel and caught the player inside. When they were told that the player had fled into the tunnel, both decided to enter it on their own. With the wooden box at the cellar end in place Grandpa turned back. With the box removed Granny came out into the cellar and walked on.
- That Grandpa holds his glasses by the corner with two fingers on the title screen was measured automatically for all four outfits. The normal and the Halloween outfit were also pictured on the title screen.
- Not tested: both of them seeing the escape with their own eyes and following, Grandpa coming out into the cellar without the box, how the passage looks to a guest and to a spectator, loading the rifle in single player, being knocked out or a change of day during the passage, separate computers and two Steam accounts.

## 0.13.3: getting stuck, not seeing, coming together and Clever Grandpa

- 259 automatic checks passed.
- Staying on the floor after waking up was reproduced in the game: when the day ended just after a hard landing, the body stayed switched off. After the fix host and guest stood up about a fifth of a second after waking. After a day that ended in a coffin the crouch button was back.
- Granny, hit at the end of a day, came back the next morning. This was also tried with the host escaped and only the guest playing.
- Grandpa calling Granny as well when he sees one person was closed at its source. In the last recordings with players walking about on their own in two rooms, the two never came for somebody at the same time. Granny came alone, to the noises she heard. With Clever Granny switched off this was only checked in an automatic test.
- With the rifle in hand Grandpa hit the host, a guest and the single player standing right in front of him.
- Clever Grandpa was tried in single player on Normal with three different beds. After losing sight of the player he found them in the first or second place he looked, all three times. In a room he was played with his option on.
- The game-over and escape scenes were pictured in the Normal, Christmas, Halloween and Nightmare outfits. Car escapes were only seen in Normal and Christmas. At the end of a room game Grandpa appeared for both host and guest.
- Not tested: Clever Grandpa through a spectator's eyes, the sounds in the scenes, separate computers, two Steam accounts, 12 real players and a relay on the internet.

## 0.13.2: Grandpa, music, sounds, walking and language

- 253 automatic checks passed. `--rules`, `--gait` and `--grandpa` each run their own part. The walking and hand checks run on both the female and the male character.
- A host and two guests, one of them with the male character, played five nights in a row. Everybody was caught every night, all three woke up every morning, and the game ended for all three after the fifth night. There was no freeze, no disconnect and no error in the log. Granny, Grandpa and ben OE were on.
- The freeze seen on the fourth night came from the moment of waking up. Waking up was tried again with host and guest, the screen opened and the game went on.
- The chase music was measured. Before the fix all five music sources were switched off when the room started, and the level in a chase was zero. After the fix the music reached full level in four seconds while a guest ran from Granny, the music of the house went down to zero, and nothing played for the host. The Halloween, Christmas and Nightmare themes each played their own chase music. The music also rose while the host was chased, while a guest ran from Grandpa, and with Grandpa in single player.
- Grandpa walked about in the game, set a trap, aimed, fired and brought the player down. The shotgun, the crossbow and the car knocked him out, and pepper spray made him stop. His rifle fell, and host and guest picked it up and shot Granny and him. Without the rifle he hit with the crowbar. That he does not turn to sounds is checked in an automatic test.
- The two shells shown for Grandpa's rifle went out one by one with each shot. On the title screen he sat on the stairs and was pictured in the outfits of all four themes. He wore his black glasses for ten seconds, put them in his pocket and put them on again twenty seconds later. For four models it was calculated that the seated body stays out of wall, floor and steps. Only his left hand touches the step by up to 7 millimetres while reaching into the pocket.
- ben OE chased and caught a player with an item: the host in five of five trials, a guest in three of three, and in one trial in single player. The item fell every time, and the sound played for host and guest. He did not chase a host or guest beside him with empty hands. The hitting rule was corrected after that: he does not hit through a door or a wall, and does not leave his target when he bumps into somebody else on the way. Three chases were tried again with the final code, and the host was caught twice and the guest once. These two cases of the new rule were only checked in an automatic test.
- ben OE's chase was not tried in the game in these cases: through a spectator's eyes, the player leaving the room during the chase, a new day starting during the chase, and separate computers.
- The female and the male character were pictured in the same movements: walking, walking backwards and sideways, crouching, crawling under a table, carrying items, gestures, coffin, falling and the car. A fault that both characters had was found on the way: the standing foot could stay in the air while landing. A test that shows the fault was written first, then it was fixed.
- Players sitting in the car were visible from inside and outside. Granny let go of the player she had killed and turned to a new target. No blood and no death screen appeared when somebody else died.
- Clever Granny walked at the game's own speeds for each difficulty, searched rooms, and bent down and entered a low passage.
- The game tests ran on one computer, in a separate copy of the game over a local address, in a visible window and with sound. The test tool placed the players. The released plugin does not contain this tool.
- Not seen in pictures: Clever Granny pretending to leave and lying in wait, her looking behind, the chase music and change of target of the mother spider, limping, being dragged in the coffin.
- Not listened to in the game: an item falling on the stairs, long sounds such as pouring petrol and the well handle, what a spectator hears, and that somebody who joins late is not hit by a burst of sounds. Their rules are checked in automatic tests.
- Voice chat was only tested by calculation and with recordings. Real microphones, unplugging a headset while talking and two separate computers were not tried.
- Separate computers, two Steam accounts, 12 real players and a relay on the internet were not tested.

## 0.13.1: Granny getting stuck and ben OE's walk

- 184 automatic checks passed. `dotnet Tests.dll --rules` runs only the enemy rules, in a second or two.
- To find Granny's faults, a player who walks about on their own and a log of every frame of Granny were used in the game. The games ran in a separate copy, on a hidden desktop and muted.
- Faults found in the logs and fixed: trembling between two rooms for nine seconds, going up and down the cellar stairs without end, not recognising the place she had reached on the stairs and waiting for seven seconds, changing her mind at every step while setting a trap, a broken-off look around, and going the wrong way for a short time during a chase.
- A separate fault appeared in a room with several players: when Granny touched a player, the game took it for the touch of the player she was watching at that time. With the body of the eliminated host beside her, she turned back and forth between a distant guest and the sound of an item and trembled for nine seconds. Now she only turns to the player who really touched her.
- When a box that Granny or ben OE had knocked over fell a second later, Granny took it for a player and turned back. Things that fall on the path they walked in the last four seconds no longer count. If a player is near, she still goes and looks.
- In five recordings on Normal with the final code (4.6 minutes in total) Granny did not tremble between two places, her feet did not slide and she did not move away from the player during a chase. Her only long stop, 29 seconds in front of a cellar door, came from the test tool putting the player back into place every half second. She opened the door at the same spot in two clean trials. In the recording of a room with guests the target switched between two players 0 times instead of 123. That recording was made before the fix for boxes.
- Known small flaw: Granny sometimes loses her way for three quarters of a second in a turn. The same time was measured with Clever Granny off, so it comes from the original game.
- In single player Granny saw a player going under a bed, bent down and looked. The chase and the capture scene were completed as well.
- ben OE's old behaviour, choosing a carrier and going after them while keeping away from players with empty hands, was removed. He touched a host and a guest with an item, hit them with the hammer, the item fell and the sound started at that moment. Then he walked on. He passed a host with empty hands and did not hit.
- ben OE visited 53 of 169 places in about six minutes of play, while 113 places were open. That he visits every place on all floors is checked in an automatic test. A full round was not waited for in the game. His longest stop was 4.8 seconds. He forced the locked back door open.
- The same collision was tried on a new day and in single player. With empty hands he did not hit in single player either.
- The game tests ran on one computer over a local address. Separate computers, two Steam accounts, 12 real players, a relay on the internet and listening to the sounds by ear were not tested.

## 0.13.0: character screen and menus with buttons

- 179 automatic checks passed. Among them: a look fits into five bytes, broken values are refused, colours only paint their own part, accessories fit both models, frequent changes of clothes are slowed down, and settings are saved together.
- The menu layout was calculated for eight window shapes: from 640x480 to 3840x2160 no line overflowed or overlapped. In the game, screenshots were taken in windows of 640x480, 800x600, 960x540, 1024x768, 1280x720 and 1720x720. English and Turkish were tried.
- Both models appeared alive on the character screen. Choosing, the arrow buttons, SURPRISE ME, RESET and DONE were operated with the mouse. In a 1920x1080 window the longest pause was 18 ms when changing clothes and 58 ms when the screen first opened.
- Two players saw each other's clothes while standing, walking, crouching, waving and falling. Clothes changed during the game were updated on the other screen.
- All former shortcuts were pressed on the main page, in the screen settings, on the character screen, in the lobby and in the room rules. None of them did anything. F10 did not work on the difficulty screen either, and the guest left with the Leave button. While the game was loading and in the house, F10 left the room.
- Joining a room, getting ready, writing a message and starting were done with buttons only. A lobby for 12 was filled with 11 lightweight fake connections, and all names and buttons fitted.
- In the house CHARACTER and SETTINGS were opened from the Esc menu, the game was resumed and the cursor locked again. The Main Menu button at the end of the game was clicked.
- Codex reviewed the new code independently. Among the faults it found, these were fixed: the second half of a double click could press a button on the new page, holding DONE could open the microphone in the lobby, a change of the shared field of view did not reach the room at once, and the model of a player who had left stayed in memory. The first three were tried again by clicking in the game.
- A player who joined late with the settings open entered the house with the settings closed and the cursor locked, and saw the host's clothes correctly.
- The game tests ran on one computer, in a separate copy of the game over a local address. The test tool moved mouse and keyboard. The released plugin does not contain this tool.
- Hat, glasses and ponytail were pictured in the coffin and under a table. A car ride and the space under a bed were not tried with the new accessories. The Steam lobby screen was only seen with Steam closed. The hold-to-talk button in the lobby opened the microphone only while held, but no real microphone was tried.
- Separate computers, two Steam accounts, 12 real players and a relay on the internet were not tested.

## 0.12.0: a car for four and a Granny with a memory

- 168 automatic checks passed. The rules for seats, engine, driving and escape and Granny's guessing and searching are tested in code that does not depend on the game.
- Codex also reviewed the car code and reported ten findings. Four were fixed: a guest trying to get out as the car starts, the seat of a rider pulled out by Granny becoming free too late, the day ending during the escape, and missing damage on a computer that missed a run. The others were examined and needed no change.
- The game tests ran on one computer, in a separate copy of the game, over a local address. The test tool placed the players, pressed keys and in some runs treated the car parts as installed. The released plugin does not contain this tool.
- Four game processes sat in four different seats, and all four computers showed the same order. The three added seats and the seated players were checked in pictures.
- Host and guest each broke through the wall as driver and escaped. A player who did not get in stayed in the house and kept playing. The floor of the tunnel behind the broken wall ends soon, so those left behind cannot go in there.
- With the garage door closed the car stopped at the door and no hit on the wall was counted. When the guest opened the door with the game's own lever, it went up on both computers and the car passed through.
- Tried: taking a free wheel, changing seats, getting out, doors locking while the car moves, the driver disconnecting in the middle of a drive, and being caught in the car. On a new day two players found the car where it had been left and used it again. A guest who joined late saw the position of the car, its lost parts and the free seats correctly.
- During the escape the player left behind was caught and the day ended. The two in the car counted as escaped, and the one left behind started the second day.
- The sound of the running engine drew Granny to the car. Standing beside it, she pulled out the host and the guest. She fell when the car hit her from the front and from behind.
- With her memory Granny found and pulled out players hiding in a bed and a coffin, kept up the chase and searched for the player she had lost. She looked into the bed in single player as well. In single player the car's original keys worked and nothing belonging to rooms was added.
- The hide button only appeared next to the bed or the coffin.
- A car full of players in a game of five was only tried in an automatic test. The sounds of headlights, engine and doors were not checked by ear. Granny's memory was not tried separately in the garden, in the old house and on every difficulty.
- Separate computers, two Steam accounts, 12 real players, a relay on the internet and every hiding place were not tested. Whether door and puzzle changes from guests obey the rules is still not checked.

## 0.11.0: poses, doors and a deep review

- 142 automatic checks passed. Most of the new checks failed on the faulty code first and passed after the fix.
- The network, game world, client and appearance code was examined by four separate reviewers. The first round gave 38 findings. The network, world and client findings were given to a second reviewer to refute, and 7 more problems were found. Codex also reviewed the appearance findings and the new code. The fixes were read by Codex once more, and the five real problems that came out were removed.
- The game tests ran on one computer, in a separate copy of the game, with muted processes and over a local address. The test tool walked the players and placed the camera. The released plugin does not contain this tool.
- A player who was hit or fell from a height collapsed as a physical body of ten parts. Being hit while standing and while crouching, falling from a height, coming to rest against a cupboard and two players falling together were tried in the game. The lengths of arms, legs and body did not change during the fall. The final poses on the screen of the fallen player and on the other screen were in the same place. The bodies were gone the next day. Falling on the stairs, under a table and in a spider's attack were not tried.
- A player crouching under a table was seen on hands and knees on the other screen. In two coffins the player sat inside and looked over the edge. A player in the car was seen in the front seat. Pictures were taken of these poses.
- ben OE opened doors and forced a locked interior door for about four seconds before he passed. In one test run he visited 66 of 128 patrol places. He went into the garden and up to the attic.
- An item that somebody tried to take from far away stayed in its place, and the guest's hand stayed empty. Picking up and dropping from close by worked. An item taken and a flag changed by a fallen guest were undone.
- In eight drops the item came to rest in the same place on both computers. The difference stayed below 0.05 game units.
- The day ended while a guest was in bed. The guest started the second day with the game's waking scene and did not count as hidden. On the second day the mother spider woke up again in the area the guest entered.
- A guest who joined late saw the open passage, the garage door, the unconscious Granny, the new position of the car and the moved item correctly.
- A lobby for 12 was filled with 11 lightweight fake connections. The remove buttons in the lobby and in the settings worked on the second press, and the list went down to 11. Long names fitted.
- The test tool destroyed an item on the guest's computer, as the game itself can, and the host refused the attempt to take it. The item reappeared in its old place, the guest took and dropped it, and it stayed in the same place on both computers. A pick-up reported from far away from its source removed the source on both sides.
- A guest with an item in hand left the room. The item did not fall beside the host but where the guest had last stood, and the host picked it up.
- A refused door movement by a fallen guest was wound back. An item that was spent in a refused action was put on the floor. These two cases were set up with the test tool.
- With the final code Granny caught a guest and the host standing apart again. Only the one who was caught fell. Between two carriers ben OE chose 94 to 106 times, the item fell when he hit, and the sound played at that moment.
- Removing a guest who joins late and never finishes loading after 160 seconds was not tried in the game. The timer, the removal and freeing the seat were tested automatically. Reporting a lost relay was only tested automatically as well.
- Separate computers, two Steam accounts, 12 real players, a relay on the internet, every hiding place, the attacks of enemies other than Granny, checking the sounds by ear and muting with two real microphones were not tested.
- Whether door and puzzle changes from guests obey the rules is still not checked. For picking up items only the distance is checked. So play only with people you trust. The host can remove a player who causes trouble.

## 0.10.0: movement, gestures, sound and security

- 112 automatic checks passed. The new ones cover smoothing of movement, the bits of gestures, stereo sound, losing a microphone, ben OE's rules for choosing a target and abuse aimed at the room.
- The game tests ran on one computer, in a separate copy of the game, with two muted processes and over a local address. The test tool walked the players, triggered the gestures and placed the camera. The released plugin does not contain this tool.
- A walking guest was recorded at 60 frames per second on the host's screen. The variation of speed around its mean was 0.33 in 0.9.3 and 0.17 in this version. The difference in speed between frames went down from 0.80 to 0.30.
- The four gestures were pictured from the front on the female and male model, and hush and point also from the side. Waving, beckoning and pointing with the lantern by a player with both hands full was seen as well. The chalk cross appeared for the host and was removed.
- The outline of a guest who fell from a height was drawn in both processes. The name was crossed out in the Tab list. When both players had fallen, the second day began and the outlines disappeared. When the fallen guest left the room, the outline was removed for the host.
- 12 footsteps were counted at the host for the walking guest. Direction, muffling behind walls and loudness were checked by calculated values, not by ear.
- The name of a muted player was shown crossed out on the settings page. The effect of muting on real speech was not tried with two microphones.
- The abuse tests covered floods of changes and voice, idle connections, connections broken off halfway, password guessing, joining with the same name and requests to the status page with a foreign address. The room stayed open and the other guest was not dropped.
- While the print on the shirt was changed, points, texture coordinates, weights and bones of both models were compared with the 0.9.3 files in Blender and found identical.
- In the previous version ben OE did not choose a player with empty hands as his target, but his patrol passed close to players. His sound could also play without an item falling. In the new version none of 200 choices gave a target while both players had empty hands. With one carrier that one was chosen in all 200 trials. With two carriers the choices split 85 to 115. The waiting time was reset by the test tool for this.
- Placed four units beside a player with empty hands, ben OE left the room. When he hit a guest and the player in single player, the item fell and the sound started at the same time. At the host the guest's item fell about 0.4 seconds after the hit, and the sound played at that moment. The pursuit ended when the target fell and died.
- Granny really caught a guest and the host standing apart. Only the one who was caught fell, and the other kept playing. When both had been caught, the second day began with two players.
- Both arms of the male model were found to be inside out. A test that catches this was written first and seen to fail, then the game file, the FBX and the generator were corrected. The black gap at a bent elbow disappeared in the game. Points, texture, weights and bones of the FBX did not change, only the facing of the arm surfaces was turned.
- Separate computers, two Steam accounts, 12 real players, every hiding place, the attacks of enemies other than Granny and unplugging the microphone while talking were not tested. Whether item and door changes from guests obey the puzzle rules is still not checked. On the relay all guests share a single counter for password attempts.

## 0.9.3: held items and lights

- 92 automatic checks passed. 53 hand slots were packed with an empty hand, the flashlight and the lantern. Unused drop points, weapon parts and contradictory choices were checked.
- 49 right-hand items and two left-hand lights were found in Granny 1.3.5. The female and male characters went through 102 trials of showing and removing a model. Position, size, material and the number of first-person parts of the visuals chosen by network data were checked. The visual copies had no extra collider or physical body.
- With 12 visual characters, the loaded and empty states of bow and gun, hiding while lying down, clearing the equipment in a fall and coming back while crouching were checked with synthetic poses. Finger joints are added inside Unity. The dead rat is taken from the local model as a single pose.
- It was tried on one computer with two game processes connected through Tailscale. The test tool changed the game's own inventory and light components. The host carried the hammer and the lantern, the guest the safe key and the flashlight. Two hands per role, the light leaving the hand, changing models, hiding flags, coming back, changing the light and emptying the hands were verified. Showing the hands to a spectator was run directly and cleared on both sides.
- The body radius of standing players was about 0.31 and their height 3.80 game units. No unwanted contact was seen between 12 active pairs of player colliders at the host. The target body of a hidden guest was switched off and came back on leaving.
- Not tested: picking up and dropping every item at its real place in the house, every bed and window, all enemy attacks, separate computers and 12 real players. Particle effects and every frame of the reload animation are not transferred. The error SteamManager::SteamAPIDebugTextHook, already present in earlier runs, was still in the test log. Steam lobbies were not tried in this round.

## 0.9.3: the current character models

- 91 automatic checks passed. Tested were the data layout of both models, texture size, joint weights, and that choosing a character keeps the other appearance bits.
- Both FBX files were opened again with Blender 5.2.3. In both, 10 bones, the weights and the material with two textures were verified. The female model has 39,834 triangles and the male model 43,290.
- Six female and six male models were created together in a Unity test scene. Each uses two renderers and has no collider. Synthetic movement, bending, holding an item, hiding, falling, coming back and changing colours were tried. Pictures were taken from the front and from behind.
- Two game processes on one computer connected over a Tailscale address. The test tool gave host and guest different choices and then swapped them. In both directions the real mesh name and the renderers of the other player were verified. For the guest Extra Locks and Limping stayed locked and Continue was hidden. In a separate menu trial Tab and two G commands changed the choice and changed it back.
- Not tested in this round: a connection over the internet between different computers, 12 real players, the character choice across a change of day and a reconnect, and how every animation looks from every side.

## 0.9.3: tests with the previous characters

- 91 automatic checks passed. 640 combinations of settings were written into a network packet and read back. The old invitation format was refused. The timing test covered every whole number between 10 and 60 seconds.
- Blender 5.2.3 exported two FBX files and read them back. The Traveller has 42 parts, 10 joints and 7560 triangles. ben OE with the hammer has 16 parts, 5 joints and 5980 triangles. Closed surfaces and the indices of the parts for the game were checked while the models were built.
- Two game processes on one computer connected through Tailscale. As guest, clicking on two boxes and a direct Continue command were tried. Choice and scene did not change. The host's changes and reversals in two boxes were followed at the guest.
- In the normal Play test the timing was not touched. After a patrol of about 47 seconds ben OE chose his target. When he hit, the sound started and the hammer in the hand fell to the floor.
- In the two-player hitting test the waiting counter was sped up by test code. First the guest and then the host carried the hammer. The right target, the falling hammer, the sound at the moment of the hit and the return to the patrol were verified in both processes.
- 12 visual models were created at the same time in Unity. 42 renderers and zero colliders were counted for each. Walking, holding an item, crouching, hiding while lying down, coming back from a fall and changing colours were tested with synthetic poses.
- In a trial with an active Granny the test tool placed her near the players. The game's own pursuit chose the host. The visible head bone moved in both processes. The same angles were recorded on both sides in the pursuit sample. There was no frame-by-frame comparison of pictures over the whole pursuit.
- A test scenario that only changes the preview loaded different difficulties in the two processes. This run was not used for visual verification. When a real change of settings was applied, Granny was invisible in both processes on Practice. She was visible in both in the active pursuit test.
- In the first two-player trial the second ownership of the item could not be verified. In the next three trials first the guest and then the host could take the item. In the last test it was also measured that the hammer was raised by more than 50 degrees in both copies.
- SteamAPIDebugTextHook and NavMesh warnings appeared in the game log during start-up. They did not stop the test connection or the patrol. No test was made with two separate Steam accounts.
- Local tests do not cover the delay between separate computers or the load of 12 people. Not every hiding place, every fall and every costume was checked by eye.

## 0.9.2: ben OE

- The test of the in-game interface ran at 1152 × 720. ben OE was not shown in the main menu, and F5 did not change this preference. With Options open the box was in the same column as Music, one row below. In the Unity mouse target test the box and the label led to the same control. A click changed the mark and kept the Music setting. After going back to the main menu and choosing Play again there was one box and the choice was kept. F5 brought back the previous value.
- A Tailscale connection was tried with two game processes on the same computer. Both clicks of the host on the box were reflected on the guest's screen. The guest's click and an F5 attempt did not change the room setting or the guest's own stored preference.
- The FBX was read back in Blender 5.2. 14 parts, 5772 triangles, five movement sections and seven materials were verified. The geometry check reported no error, warning or skipped check.
- In normal Play the setting was switched off and on with F5. The game's function InventoryController.CheckInventory took the hammer out of the hand. Hammer(Clone) was created on the floor. The model had 14 renderers and zero colliders. The walk starting from point Nav3 upstairs, following the target, raising the arm, hitting from close by and walking on afterwards were observed.
- Two Granny processes on one computer connected over a Tailscale IPv4 address. The guest received the host's choice to switch off and on. Guest and host held the hammer in turn. ben OE walked in both copies, the sound started at the moment of the hit for both targets and the hammer fell. After the second hit the character was still visible in both copies. Positions from the network are smoothed, so the movement can differ slightly between the two screens.
- The sound was taken from the sound track of the supplied video. Silence at both ends was shortened. The package contains 1.90 seconds of 48 kHz, 16-bit mono PCM sound.
- With the game's sound off, AudioSource.isPlaying of the supplied recording was measured as active in normal Play and in both co-op processes for both targets. 88 automatic checks passed. The proximity test ruled out other floors, places out of range and invalid coordinates.
- The trials ran muted in a separate copy of the game. The encounter counters were sped up in the test. Not verified: real waiting times, every item, the geometry of every room, joining late during an encounter, two physical computers and the sound by ear.

## 0.9.1: verification of the package

- The changes in the 0.9.0 sources and the original Traveller model were kept. Only the version labels were raised to 0.9.1.
- The Release builds of `Orphans.csproj`, `tests/Tests.csproj` and `service/Orphans.Service.csproj` passed with zero warnings and zero errors.
- The complete isolated .NET test suite, the integration over a real virtual IPv4 socket and 12 connections through the relay passed.
- The installed live DLL was not touched. 0.9.1 was only prepared as a new package.

## 0.9.0: fixes for sight and themes

- Two muted Granny 1.3.5 processes on the same computer connected over Tailscale IPv4. In a separate copy test code controlled player position, hiding, items and menu input. The released plugin does not contain this code.
- Default, Halloween, Christmas and Nightmare were tried in separate sessions. The choice in the guest's read-only menu, the sky of the house, the active theme objects, costumes, music objects and object identities in the network were compared. In every session the guest took and dropped the hammer. Ownership and the dropped object were verified in both copies.
- 83 automatic checks passed. It was also checked that the preview and the final choice are read correctly from the network packet for 160 combinations of theme, difficulty, lighting, lock and intro options.
- The visible model had 29 renderers and zero colliders. The guest's body width was 0.62 instead of 0.40 and the diameter of the side sight targets 0.21 instead of 1.08 game units. These values matched the original player.
- In one trial a guest in clear view was seen, and when a wall came between, all three sight points were blocked. In a separate trial the guest was placed in front of Granny while the host was hiding. The game decided about seeing, following and capture. Only the guest fell and began to spectate. The host stayed in the same day and no blood appeared on their screen.
- With Default, special theme objects stayed off. With Nightmare, the sky, the moonlight, the hanging blood and two rats became active in both games. The animation identity of both rats was measured as 3467126873 on both sides.
- Pumpkins, skulls, three bats and the skeleton were watched in the Halloween scene. A 123-degree turn applied to a pumpkin was measured at the guest. In the skeleton's attack trial the screen effect was triggered for the targeted guest.
- At the Halloween cauldron, test code called the game's OnTriggerEnter event with the DeadRat collider at the guest. After the host confirmed the event, the explosion started in both games and the ghost became active. When the explosion ended, the ghost stayed active on both sides. The full flow of throwing the rat by hand was not tried.
- In the Christmas scene the packages opened by the guest, the ornament they revealed and its use were verified. After the local wait of 10 seconds of the little Santa, the same animation identity and movement were observed in both games. Path finding ran only at the host.
- Not verified: two physical computers, a real game of 12, all hiding places, shooting the rat, repeating all theme events across a change of day or after joining late, and long network delay. The sounds were not heard in the muted test. The error SteamManager.SteamAPIDebugTextHook is also present in the start-up log of the isolated game.

## 0.9.0: fixes for the Traveller

The version label 0.9.0 was tried in the main menu of an isolated copy of the game at 1152 × 720 and 1920 × 1080 and with text sizes of 75, 100 and 125 percent. The text of the label, its visibility, that it does not block clicks and that its margins at the bottom right are equal were verified. The label was not measured separately in a multiplayer session. 82 automatic checks passed.

The gameplay trials below were made with the 0.8.0 Travellers build.

- The original FBX made with Blender 5.2 was read back. 10 movement points, 29 parts and 2516 triangles were verified. When new colours were assigned to the source model, the SHA-256 of the runtime geometry did not change.
- Two muted Granny 1.3.5 processes on the same computer connected over Tailscale IPv4. In the test copy, input and some game states were triggered by code. The released DLL does not contain the test code.
- The other player's model stayed active while the hiding flag was on and off on both sides. When the host hid, the targets of Granny, the attic spider and the sewer spider moved to the guest. When the chased player changed at the guest, the music object was switched off. Because the sound was off, audible sound was not verified.
- When the hammer was activated in both hands at once, one owner remained. In a separate trial the host took it first, the second copy was prevented at the guest, the host dropped it and the guest took it again. When the guest opened a Christmas package, the ornament appeared in both games. Taking and using the ornament was started by the guest and by the host in separate trials. It was verified that the gift component is deleted after opening.
- A death event for the guest was triggered by the host. The guest fell and watched the host. The host saw the fallen model and survived the first day, and all four layers of blood stayed transparent. Local pause, chat and the guest's return to the main menu were tried as well.
- The plugin and the test project gave zero errors and warnings in the Release build. The tests for network, item order, target identities and model data passed.
- Not tested by hand: two separate computers, a long natural chase, all table, bed and window passages, bomb physics on different floors, all attacks of the Christmas character and joining late with every theme. Joining through Steam with two accounts was not tried. The logs of the isolated games contain the SteamManager.SteamAPIDebugTextHook warning that was seen before.

## 0.8.0: VPN and verification

- The Release builds of `Orphans.csproj`, `tests/Tests.csproj` and `service/Orphans.Service.csproj` passed with zero warnings and zero errors.
- The complete .NET test suite passed on isolated ports. Verified were the VPN chooser, address filtering for Radmin VPN and Hamachi, an invitation with a custom host port, the TLS password and READY, and 12 connections through the relay.
- An encrypted TLS socket connection over a real Tailscale IPv4 address passed, with the host on `IPAddress.Any` and a non-loopback guest. For Radmin VPN and Hamachi the adapter filtering and the same IPv4/TCP path were tested. A test with their own clients on two physical computers is still needed.
- In two isolated Granny 1.3.5 processes with 0.8.0, Tailscale IPv4 with TCP 38641, encrypted TLS, the READY gate, starting by the host and the shared change of day passed. The released DLL contains no QA hook.
- Two muted copies of Granny on the same computer used the IPv4 address of the Tailscale adapter for the encrypted direct connection. The address the mod found with F5 matched the one given by the Tailscale client. The Windows network table confirmed that the guest process connected to this address over TCP 38641. A second physical computer was not tried.
- In the test copy the keys were given by code. A temporary file was used instead of the clipboard, and the focus check was switched off in the test so that it could run in the background. Verified were the host waiting for a player who is not ready, the password and the difficulty preview at the guest, undoing changes, voice range, chat and the settings screens.
- In the tenth second of the intro the local skip component was active at the host and off at the guest. The test triggered the host's move to the house by a scene change. A physical click on the real skip button was not tried. Game time went on while the local pause panel was open for both players. When the guest returned to the main menu, the host stayed in the house.
- The .NET tests cover real TLS with simulated Steam packets, trying again after a wrong password, chat, artificial voice blocks, voice range, and spreading and undoing the outfit colour. On a separate local relay 12 connections including the host were verified.
- A third copy of the game on the same computer joined the running game with the same password invitation after the first guest had returned to the main menu. In the first trial the menu check blocked the test steps in the house. After the test was corrected, it was verified that a new seat was assigned, that the house had finished synchronizing, that character control was on and that the host received the new guest's message. Not every object changed earlier by another player was compared one by one.
- The network test checked joining on the fourth day, the first synchronization request, skipping old events and not giving out a used seat again.
- Two real Steam accounts, microphone recording and physical sound output were not tried. The voice test opened no device. There was no complete game test for all puzzle, escape, death, hiding, trap and AI states. For general item and scene events the trusted-client assumption still holds.

# Orphans 0.7.7: menu and lobby

- With two muted Granny processes and Turkish and English menus, creating a room, adding a custom port to the invitation, pasting the invitation, the guest getting ready and both sides reaching the shared settings were verified. The Turkish test used F8, the English one keyboard selection and Enter.
- In the test copy the keys were given by a program. A temporary test file replaced the real Windows clipboard. It was checked that an example address in Tailscale form is read correctly from the invitation. The connection attempt was redirected to a local address on the same computer. The layout of the text on screen was checked from the drawing data in the game.
- The .NET tests cover pasting an address after a password invitation, the number of ready players matching on both sides, cancelling readiness and getting ready again. It was also verified that a host and 11 clients connect through a local relay.
- Tailscale between separate computers, a live Steam lobby, the Windows clipboard and playing in the house were not tried in the game test of this version. The test code was not included in the released package.

# Orphans 0.7.1: theme fix

- In the previous version guests received the right name in the Game Theme field, but the menu objects for Halloween, Christmas and Nightmare stayed off for them.
- After the fix a host and two guests, running separately on the same computer, switched between the four themes. The theme text, the pumpkin, Santa and the nightmare trap matched in all three processes. The guests' theme control stayed locked.
- In a house opened with Nightmare all three processes showed the same moonlight and sky. In the second trial all three players returned to the lobby with Back. Started with Halloween, the Halloween objects and the sky became active in all three houses.
- The tests used the states of Unity objects instead of the picture of the menu. It was not tried over the internet on separate computers. Tests that read the theme from the preview and the final choice were added for 160 combinations of settings.

# Orphans 0.7.6 alpha: verification notes

- The `ORPHANS-8` password invitation, TLS challenge/HMAC verification and not storing the password in plain text were added. In tests with real sockets, connecting with the right password, refusing a wrong or missing one and old invitations without a password all passed. The flow of a Direct IP room with password and READY passed in two separate Granny processes as well, and the production `0.7.6` payload was verified.
- The guest's READY flag was added to the existing pose field. With `StartReady` the host cannot start before the connected guests are ready. Spreading READY and the change to loading were tested. F1/F9 in the host menu, F8 READY for guests and entering a password with O were added.
- The Steam Lobby flat API layer, the public and friends list, parsers for lobby ID, Steam URL and host SteamID, lobby metadata and sending the invitation by chat were added. Neither the invitation nor a plain-text password is written into the lobby data. The invitation is sent to the members' chat.
- An explicit resolver for the native `steam_api64` and a Harmony hook for the main menu in multiplayer only were added. The local pause on Esc was kept.
- Steam user/pipe initialization could not be verified in the isolated test copy. Creating and joining a live Steam lobby, inviting a friend and playing through the relay with two Steam accounts are not verified yet. A Steam host needs relay.txt. Direct IP is not UDP/27777, it uses the existing TCP/TLS and port 38641.
- A two-process gameplay test of the main menu hook with the physical Esc and Main menu buttons has not been made yet.

# Orphans 0.7.5 alpha: verification notes

- A local status dashboard at `127.0.0.1:38640` was added for Direct IP rooms. `/health`, `/api/status` and the HTML view show listener health, port, room stage and connected player seats. Peer IP addresses are not revealed.
- The listener port and the active state were recorded when a room opened. With production `Room`/`StatusServer` code in two separate Granny processes, the Direct IP connection, both players appearing on the dashboard and the list going down to one when the guest left were verified. The test was run with an isolated QA hook and does not replace playing by hand with the menu keys.
- The ngrok raw TCP endpoint was not used, because the free account asked for a card. Tailscale with Direct IP was chosen, and the ngrok code, password and package artifacts were removed.
- Different physical computers, an internet connection through Tailscale and an exact visual match of all original game mechanics are not verified yet.

# Orphans 0.7.0 alpha: verification notes

Granny 1.3.5, Windows x64, Steam 26572705, Unity 6000.0.68f1. Muted and separate game processes ran in a local test copy. In the tests part of the input was applied directly to the game's local fields, clips and events. The released DLL contains no automatic test code.

## Session and world

- The CanvasGroup error on the guest's settings screen and the IL2CPP type error while scanning for traps were reproduced. After the fix host and guest reached the settings and the house. Going back to the lobby with Back and starting the same session again was tried.
- The local player and the guest opened and closed a drawer in turn. Label, open flag and local position matched in both games in four transitions. A change from out of range was not accepted.
- The hit flags of host and guest were tried. In shotgun and crossbow events Granny's original model was seen to be switched off at both ends. A bullet hit was not verified by playing by hand.
- In four game processes, opening and undoing the hanging and crawling objects of the book scene and its sound object was tried. Four seats reached the same driver and a shared passenger mask of 15. Driving and escaping by car were not verified from start to finish.
- A fault was seen when a trap created below a player went off too early. The trigger was delayed until the local player is connected. In the repeated test being caught at the guest and the local release event were followed at both ends. How long the key has to be held was not tried by hand.
- The change of a single victim to spectating, the two visual parts of the watched crossbow and the pointer information were measured. The other player could still move. The local time scale returned from zero to one. When everybody had fallen, both games went on to the second day.
- In a test sped up to the fifth day the death mask was 0, 1, 3. The two games started different local final scenes. This test is not an uninterrupted five-day game.
- With loader 794, local interop was generated in the cmmdx256 folder and the version check passed. The package contains no compiled game files from the old game folder.

## Network

Separate .NET tests cover packet limits, broken invitations, loss of session and connection, and item and character events. In the test for 12, a host and 11 real TLS clients connected through a local relay. Twelve separate game processes were not used. General internet delay, an external service and live Epic and Game Jolt logins were not verified.

## Open test scope

Playing by hand is needed for all combinations of attacks and hiding with the two spiders, the frame-by-frame accuracy of Granny's sight and head movement, every puzzle, every door, the reset of every object, mixed escapes, the interface at different resolutions and the visual match of the spectator light. The rule for the shared world is in AGENTS.md. This list does not promise that there are no faults.

# 0.7.4: maintenance notes

- A fixed-window IP limit, a limit of 64 open sign-ins in total and a limit of 8 open sign-ins per IP were added for sign-in requests. The time window is covered by deterministic tests.
- The outgoing and incoming synchronization queues were limited. Only position and visual samples can be merged. For physics, falling and critical game events an overflow is reported openly. Tests for queue overflow were added.
- The test project was moved to .NET 10. The plugin stayed on `net6.0`, because the pinned BepInEx 794 loader is .NET 6. Compatibility of the loader with a newer runtime was not verified.
- How the 32-bit FNV object path keys behave with collisions and with names of objects created at runtime still has to be verified by hand. Checking general guest Flag/Active changes against the puzzle rules is documented within the trusted-client alpha.
