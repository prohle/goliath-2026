// Ghost registry: 100 frozen variants. Generated once by claude-haiku-5.5 under the
// parameter space in the Goliath design. Do not edit without a PM review.
//
// Assignment rule (reproducible): body and ability follow id mod 8 in the cycle listed
// in BODIES and ABILITIES. Hue band is (id-1) mod 12. Values are hand-set per row.
//
// PM-reviewed unfreeze (brief 11, task 3.5): `crawler` is the ninth body, the half-torso that drags
// itself on its hands. Twelve rows moved to it, the exception to the id-mod-8 rule: ids 9 28 34 40 51
// 54 68 74 77 83 87 97 (two each from hood/blob/skull/tall, one each from the other four), leaving
// 11 per body and 12 crawlers. Every crawler has hp 2 and speed 0.6-0.7; sizes were already 0.7-1.1.
// Crawlers cannot hold a bow, so the moved tank/arrow/fireball rows took march, fast-dodge, splitter,
// bomber or healer. Names, hues, emissive and opacity are unchanged. Frozen again after the move.

export interface GhostVariant {
  id: number; // 1..100
  name: string; // two words
  body: string; // hood | blob | skull | tall | squat | spindly | crowned | horned | crawler
  hue: number; // 0..360
  emissive: number; // 0.2..1.0
  opacity: number; // 0.5..0.9
  size: number; // 0.5..2.2
  ability: string; // march | arrow | fireball | fast-dodge | splitter | healer | tank | bomber
  hp: number; // 1..5
  speed: number; // 0.6..1.4
}

export const REGISTRY: GhostVariant[] = [
  { id: 1, name: 'Pudding Crumb', body: 'hood', hue: 0, emissive: 0.35, opacity: 0.7, size: 0.9, ability: 'march', hp: 2, speed: 1.15 },
  { id: 2, name: 'Spectral Steve', body: 'blob', hue: 37, emissive: 0.6, opacity: 0.6, size: 0.6, ability: 'fast-dodge', hp: 1, speed: 1.35 },
  { id: 3, name: 'Wailing Wendy', body: 'skull', hue: 74, emissive: 0.45, opacity: 0.75, size: 1.2, ability: 'tank', hp: 3, speed: 1.0 },
  { id: 4, name: 'Dread Dennis', body: 'tall', hue: 111, emissive: 0.3, opacity: 0.85, size: 1.0, ability: 'arrow', hp: 2, speed: 1.2 },
  { id: 5, name: 'Phantom Pete', body: 'squat', hue: 148, emissive: 0.5, opacity: 0.6, size: 1.6, ability: 'splitter', hp: 4, speed: 0.85 },
  { id: 6, name: 'Moan Mabel', body: 'spindly', hue: 155, emissive: 0.8, opacity: 0.5, size: 0.5, ability: 'bomber', hp: 1, speed: 1.4 },
  { id: 7, name: 'Boo Barbara', body: 'crowned', hue: 192, emissive: 0.9, opacity: 0.8, size: 1.1, ability: 'fireball', hp: 2, speed: 1.05 },
  { id: 8, name: 'Haunt Harold', body: 'horned', hue: 229, emissive: 0.4, opacity: 0.7, size: 1.4, ability: 'healer', hp: 3, speed: 0.95 },
  { id: 9, name: 'Shade Sheila', body: 'crawler', hue: 266, emissive: 0.25, opacity: 0.55, size: 0.8, ability: 'march', hp: 2, speed: 0.65 },
  { id: 10, name: 'Grave Gus', body: 'blob', hue: 273, emissive: 1.0, opacity: 0.9, size: 2.1, ability: 'fast-dodge', hp: 5, speed: 0.65 },
  { id: 11, name: 'Wraith Wilbur', body: 'skull', hue: 310, emissive: 0.55, opacity: 0.65, size: 0.7, ability: 'tank', hp: 1, speed: 1.3 },
  { id: 12, name: 'Spooky Spud', body: 'tall', hue: 347, emissive: 0.7, opacity: 0.8, size: 1.3, ability: 'arrow', hp: 3, speed: 1.0 },
  { id: 13, name: 'Ghoul Gerald', body: 'squat', hue: 24, emissive: 0.3, opacity: 0.9, size: 0.9, ability: 'splitter', hp: 2, speed: 1.1 },
  { id: 14, name: 'Ashen Annie', body: 'spindly', hue: 31, emissive: 0.2, opacity: 0.65, size: 1.7, ability: 'bomber', hp: 4, speed: 0.8 },
  { id: 15, name: 'Murky Murray', body: 'crowned', hue: 68, emissive: 0.65, opacity: 0.55, size: 0.6, ability: 'fireball', hp: 1, speed: 1.25 },
  { id: 16, name: 'Creepy Carl', body: 'horned', hue: 105, emissive: 0.5, opacity: 0.7, size: 1.05, ability: 'healer', hp: 2, speed: 1.2 },
  { id: 17, name: 'Chill Chester', body: 'hood', hue: 142, emissive: 0.85, opacity: 0.8, size: 1.35, ability: 'march', hp: 3, speed: 0.95 },
  { id: 18, name: 'Fog Fiona', body: 'blob', hue: 179, emissive: 0.4, opacity: 0.6, size: 0.9, ability: 'fast-dodge', hp: 2, speed: 1.15 },
  { id: 19, name: 'Rattle Rita', body: 'skull', hue: 186, emissive: 0.6, opacity: 0.75, size: 0.8, ability: 'tank', hp: 1, speed: 1.3 },
  { id: 20, name: 'Drip Duncan', body: 'tall', hue: 223, emissive: 0.35, opacity: 0.85, size: 1.8, ability: 'arrow', hp: 4, speed: 0.9 },
  { id: 21, name: 'Gloom Gordon', body: 'squat', hue: 260, emissive: 0.5, opacity: 0.75, size: 1.1, ability: 'splitter', hp: 2, speed: 1.1 },
  { id: 22, name: 'Cobweb Connie', body: 'spindly', hue: 297, emissive: 0.6, opacity: 0.6, size: 1.2, ability: 'bomber', hp: 3, speed: 1.0 },
  { id: 23, name: 'Eerie Ernie', body: 'crowned', hue: 304, emissive: 0.9, opacity: 0.9, size: 0.75, ability: 'fireball', hp: 1, speed: 1.35 },
  { id: 24, name: 'Sheet Shirley', body: 'horned', hue: 341, emissive: 0.3, opacity: 0.7, size: 1.0, ability: 'healer', hp: 2, speed: 1.2 },
  { id: 25, name: 'Hollow Hank', body: 'hood', hue: 18, emissive: 0.7, opacity: 0.85, size: 1.45, ability: 'march', hp: 3, speed: 0.9 },
  { id: 26, name: 'Wisp Winston', body: 'blob', hue: 55, emissive: 0.55, opacity: 0.5, size: 1.5, ability: 'fast-dodge', hp: 4, speed: 0.8 },
  { id: 27, name: 'Bogey Bob', body: 'skull', hue: 62, emissive: 0.45, opacity: 0.6, size: 0.65, ability: 'tank', hp: 1, speed: 1.25 },
  { id: 28, name: 'Doom Doris', body: 'crawler', hue: 99, emissive: 0.8, opacity: 0.65, size: 0.95, ability: 'march', hp: 2, speed: 0.64 },
  { id: 29, name: 'Pallid Pearl', body: 'squat', hue: 136, emissive: 0.35, opacity: 0.8, size: 1.25, ability: 'splitter', hp: 3, speed: 0.95 },
  { id: 30, name: 'Bone Baron', body: 'spindly', hue: 173, emissive: 0.85, opacity: 0.9, size: 2.0, ability: 'bomber', hp: 5, speed: 0.6 },
  { id: 31, name: 'Grim Gertie', body: 'crowned', hue: 180, emissive: 0.6, opacity: 0.75, size: 1.15, ability: 'fireball', hp: 2, speed: 1.1 },
  { id: 32, name: 'Sallow Sid', body: 'horned', hue: 217, emissive: 0.5, opacity: 0.7, size: 0.7, ability: 'healer', hp: 1, speed: 1.3 },
  { id: 33, name: 'Dusk Dolores', body: 'hood', hue: 254, emissive: 0.6, opacity: 0.6, size: 1.1, ability: 'march', hp: 3, speed: 0.95 },
  { id: 34, name: 'Mist Mort', body: 'crawler', hue: 291, emissive: 0.45, opacity: 0.85, size: 1.0, ability: 'fast-dodge', hp: 2, speed: 0.68 },
  { id: 35, name: 'Howl Walt', body: 'skull', hue: 328, emissive: 0.6, opacity: 0.65, size: 1.65, ability: 'tank', hp: 4, speed: 0.8 },
  { id: 36, name: 'Ghastly Greg', body: 'tall', hue: 335, emissive: 0.3, opacity: 0.9, size: 0.85, ability: 'arrow', hp: 1, speed: 1.3 },
  { id: 37, name: 'Tomb Tina', body: 'squat', hue: 12, emissive: 0.7, opacity: 0.7, size: 1.05, ability: 'splitter', hp: 2, speed: 1.1 },
  { id: 38, name: 'Spirit Sal', body: 'spindly', hue: 49, emissive: 0.85, opacity: 0.8, size: 1.3, ability: 'bomber', hp: 3, speed: 1.0 },
  { id: 39, name: 'Lurid Lenore', body: 'crowned', hue: 86, emissive: 0.9, opacity: 0.55, size: 0.6, ability: 'fireball', hp: 1, speed: 1.35 },
  { id: 40, name: 'Lurk Lou', body: 'crawler', hue: 93, emissive: 0.4, opacity: 0.8, size: 0.95, ability: 'healer', hp: 2, speed: 0.69 },
  { id: 41, name: 'Creak Cora', body: 'hood', hue: 130, emissive: 0.55, opacity: 0.6, size: 1.45, ability: 'march', hp: 3, speed: 0.9 },
  { id: 42, name: 'Vapor Vince', body: 'blob', hue: 167, emissive: 0.35, opacity: 0.75, size: 1.1, ability: 'fast-dodge', hp: 2, speed: 1.05 },
  { id: 43, name: 'Banshee Bill', body: 'skull', hue: 204, emissive: 0.9, opacity: 0.8, size: 2.2, ability: 'tank', hp: 5, speed: 0.7 },
  { id: 44, name: 'Shroud Sully', body: 'tall', hue: 211, emissive: 0.5, opacity: 0.65, size: 0.75, ability: 'arrow', hp: 1, speed: 1.25 },
  { id: 45, name: 'Ember Edna', body: 'squat', hue: 248, emissive: 0.9, opacity: 0.7, size: 0.95, ability: 'splitter', hp: 2, speed: 1.2 },
  { id: 46, name: 'Rust Rupert', body: 'spindly', hue: 285, emissive: 0.4, opacity: 0.85, size: 1.2, ability: 'bomber', hp: 3, speed: 0.95 },
  { id: 47, name: 'Ichor Ivy', body: 'crowned', hue: 322, emissive: 0.6, opacity: 0.6, size: 1.15, ability: 'fireball', hp: 2, speed: 1.1 },
  { id: 48, name: 'Wight Winnie', body: 'horned', hue: 359, emissive: 0.8, opacity: 0.7, size: 0.9, ability: 'healer', hp: 1, speed: 1.3 },
  { id: 49, name: 'Smog Stanley', body: 'hood', hue: 6, emissive: 0.3, opacity: 0.8, size: 1.6, ability: 'march', hp: 4, speed: 0.85 },
  { id: 50, name: 'Mourn Mo', body: 'blob', hue: 43, emissive: 0.7, opacity: 0.5, size: 0.65, ability: 'fast-dodge', hp: 1, speed: 1.4 },
  { id: 51, name: 'Tallow Tom', body: 'crawler', hue: 80, emissive: 0.5, opacity: 0.75, size: 1.0, ability: 'bomber', hp: 2, speed: 0.62 },
  { id: 52, name: 'Gravel Gwen', body: 'tall', hue: 117, emissive: 0.6, opacity: 0.6, size: 1.35, ability: 'arrow', hp: 3, speed: 1.0 },
  { id: 53, name: 'Chain Charlie', body: 'squat', hue: 124, emissive: 0.9, opacity: 0.85, size: 0.8, ability: 'splitter', hp: 1, speed: 1.3 },
  { id: 54, name: 'Whisper Wes', body: 'crawler', hue: 161, emissive: 0.4, opacity: 0.7, size: 1.1, ability: 'bomber', hp: 2, speed: 0.67 },
  { id: 55, name: 'Chatter Stu', body: 'crowned', hue: 198, emissive: 0.75, opacity: 0.65, size: 1.0, ability: 'fireball', hp: 3, speed: 0.9 },
  { id: 56, name: 'Clammy Clara', body: 'horned', hue: 235, emissive: 0.5, opacity: 0.9, size: 1.75, ability: 'healer', hp: 4, speed: 0.8 },
  { id: 57, name: 'Stale Pat', body: 'hood', hue: 242, emissive: 0.6, opacity: 0.55, size: 0.55, ability: 'march', hp: 1, speed: 1.3 },
  { id: 58, name: 'Moldy Morty', body: 'blob', hue: 279, emissive: 0.5, opacity: 0.8, size: 0.9, ability: 'fast-dodge', hp: 2, speed: 1.2 },
  { id: 59, name: 'Sepulchre Sam', body: 'skull', hue: 316, emissive: 0.7, opacity: 0.6, size: 1.25, ability: 'tank', hp: 3, speed: 0.95 },
  { id: 60, name: 'Cinder Carla', body: 'tall', hue: 353, emissive: 0.95, opacity: 0.75, size: 0.7, ability: 'arrow', hp: 1, speed: 1.25 },
  { id: 61, name: 'Yowl Yvonne', body: 'squat', hue: 0, emissive: 0.45, opacity: 0.7, size: 1.05, ability: 'splitter', hp: 2, speed: 1.1 },
  { id: 62, name: 'Nether Nate', body: 'spindly', hue: 37, emissive: 0.6, opacity: 0.85, size: 1.6, ability: 'bomber', hp: 4, speed: 0.9 },
  { id: 63, name: 'Hex Hilda', body: 'crowned', hue: 74, emissive: 0.35, opacity: 0.65, size: 0.85, ability: 'fireball', hp: 1, speed: 1.35 },
  { id: 64, name: 'Dismal Dave', body: 'horned', hue: 111, emissive: 0.8, opacity: 0.6, size: 1.45, ability: 'healer', hp: 3, speed: 1.0 },
  { id: 65, name: 'Lantern Lorna', body: 'hood', hue: 148, emissive: 0.9, opacity: 0.5, size: 1.2, ability: 'march', hp: 2, speed: 1.1 },
  { id: 66, name: 'Limp Larry', body: 'blob', hue: 155, emissive: 0.55, opacity: 0.8, size: 0.6, ability: 'fast-dodge', hp: 1, speed: 1.4 },
  { id: 67, name: 'Ghostly Gabe', body: 'skull', hue: 192, emissive: 0.4, opacity: 0.75, size: 1.5, ability: 'tank', hp: 4, speed: 0.85 },
  { id: 68, name: 'Scream Sadie', body: 'crawler', hue: 229, emissive: 0.7, opacity: 0.85, size: 0.95, ability: 'splitter', hp: 2, speed: 0.6 },
  { id: 69, name: 'Mummy Moose', body: 'squat', hue: 266, emissive: 0.8, opacity: 0.75, size: 2.0, ability: 'splitter', hp: 5, speed: 0.62 },
  { id: 70, name: 'Bonesy Bruce', body: 'spindly', hue: 273, emissive: 0.5, opacity: 0.6, size: 1.1, ability: 'bomber', hp: 3, speed: 1.0 },
  { id: 71, name: 'Brine Bonnie', body: 'crowned', hue: 310, emissive: 0.8, opacity: 0.7, size: 0.7, ability: 'fireball', hp: 1, speed: 1.3 },
  { id: 72, name: 'Rot Rocco', body: 'horned', hue: 347, emissive: 0.4, opacity: 0.8, size: 1.0, ability: 'healer', hp: 2, speed: 1.1 },
  { id: 73, name: 'Wobble Wanda', body: 'hood', hue: 24, emissive: 0.6, opacity: 0.7, size: 1.3, ability: 'march', hp: 3, speed: 0.95 },
  { id: 74, name: 'Cloak Clyde', body: 'crawler', hue: 31, emissive: 0.5, opacity: 0.6, size: 0.85, ability: 'fast-dodge', hp: 2, speed: 0.7 },
  { id: 75, name: 'Mildew Marge', body: 'skull', hue: 68, emissive: 0.75, opacity: 0.9, size: 0.75, ability: 'tank', hp: 1, speed: 1.25 },
  { id: 76, name: 'Lich Lyle', body: 'tall', hue: 105, emissive: 0.9, opacity: 0.75, size: 1.7, ability: 'arrow', hp: 4, speed: 0.8 },
  { id: 77, name: 'Crawling Clem', body: 'crawler', hue: 142, emissive: 0.3, opacity: 0.65, size: 1.05, ability: 'splitter', hp: 2, speed: 0.6 },
  { id: 78, name: 'Ghoulish Gina', body: 'spindly', hue: 179, emissive: 0.65, opacity: 0.8, size: 1.4, ability: 'bomber', hp: 3, speed: 0.9 },
  { id: 79, name: 'Wane Wendell', body: 'crowned', hue: 186, emissive: 0.55, opacity: 0.55, size: 0.9, ability: 'fireball', hp: 1, speed: 1.3 },
  { id: 80, name: 'Dank Dwight', body: 'horned', hue: 223, emissive: 0.6, opacity: 0.7, size: 1.1, ability: 'healer', hp: 2, speed: 1.05 },
  { id: 81, name: 'Crypt Crispin', body: 'hood', hue: 260, emissive: 0.4, opacity: 0.85, size: 1.2, ability: 'march', hp: 3, speed: 1.0 },
  { id: 82, name: 'Hearse Harriet', body: 'blob', hue: 297, emissive: 0.5, opacity: 0.6, size: 1.85, ability: 'fast-dodge', hp: 4, speed: 0.75 },
  { id: 83, name: 'Sable Sonny', body: 'crawler', hue: 304, emissive: 0.8, opacity: 0.75, size: 0.9, ability: 'healer', hp: 2, speed: 0.66 },
  { id: 84, name: 'Gasp Gilbert', body: 'tall', hue: 341, emissive: 0.45, opacity: 0.8, size: 0.65, ability: 'arrow', hp: 1, speed: 1.35 },
  { id: 85, name: 'Ossuary Oscar', body: 'squat', hue: 18, emissive: 0.3, opacity: 0.9, size: 1.15, ability: 'splitter', hp: 2, speed: 1.2 },
  { id: 86, name: 'Pewter Phoebe', body: 'spindly', hue: 55, emissive: 0.7, opacity: 0.6, size: 1.35, ability: 'bomber', hp: 3, speed: 0.95 },
  { id: 87, name: 'Gloaming Glen', body: 'crawler', hue: 62, emissive: 0.85, opacity: 0.7, size: 1.0, ability: 'fast-dodge', hp: 2, speed: 0.63 },
  { id: 88, name: 'Drool Dexter', body: 'horned', hue: 99, emissive: 0.5, opacity: 0.65, size: 0.75, ability: 'healer', hp: 1, speed: 1.25 },
  { id: 89, name: 'Vile Vera', body: 'hood', hue: 136, emissive: 0.4, opacity: 0.55, size: 1.55, ability: 'march', hp: 4, speed: 0.9 },
  { id: 90, name: 'Gravy Sheryl', body: 'blob', hue: 173, emissive: 0.75, opacity: 0.85, size: 2.15, ability: 'fast-dodge', hp: 5, speed: 0.65 },
  { id: 91, name: 'Soot Abe', body: 'skull', hue: 180, emissive: 0.5, opacity: 0.8, size: 1.1, ability: 'tank', hp: 3, speed: 1.0 },
  { id: 92, name: 'Shriek Shane', body: 'tall', hue: 217, emissive: 0.6, opacity: 0.7, size: 0.9, ability: 'arrow', hp: 2, speed: 1.2 },
  { id: 93, name: 'Bleak Bruno', body: 'squat', hue: 254, emissive: 0.35, opacity: 0.9, size: 0.8, ability: 'splitter', hp: 1, speed: 1.3 },
  { id: 94, name: 'Bertie Bloat', body: 'spindly', hue: 291, emissive: 0.65, opacity: 0.75, size: 1.5, ability: 'bomber', hp: 4, speed: 0.85 },
  { id: 95, name: 'Frost Frankie', body: 'crowned', hue: 328, emissive: 0.8, opacity: 0.6, size: 1.1, ability: 'fireball', hp: 2, speed: 1.1 },
  { id: 96, name: 'Vampy Vic', body: 'horned', hue: 335, emissive: 0.5, opacity: 0.85, size: 1.2, ability: 'healer', hp: 3, speed: 0.9 },
  { id: 97, name: 'Dire Dolly', body: 'crawler', hue: 12, emissive: 0.6, opacity: 0.7, size: 0.9, ability: 'march', hp: 2, speed: 0.7 },
  { id: 98, name: 'Crimson Chuck', body: 'blob', hue: 49, emissive: 0.75, opacity: 0.6, size: 1.0, ability: 'fast-dodge', hp: 2, speed: 1.15 },
  { id: 99, name: 'Bloody Boris', body: 'skull', hue: 86, emissive: 0.4, opacity: 0.75, size: 1.45, ability: 'tank', hp: 3, speed: 1.0 },
  { id: 100, name: 'Tombstone Tim', body: 'tall', hue: 93, emissive: 0.55, opacity: 0.8, size: 0.85, ability: 'arrow', hp: 2, speed: 1.1 },
];
