"""Brief 29 + 32 + 34: the bestiary's riddles and the new movement classes.

  python3 tools/bestiary_b34.py

Adds to every record in data/bestiary.json: `excuse` (the lie it tells about how it died, in its own
voice), `callout` (the truth that breaks it), `flies` (Casper locomotion, brief 34) and `archer` (fires
arrows, brief 34). Adds `specials`: the witch (101) and the jack-o'-lantern (102), brief 32, kept out of
`creatures` so the 100-record contract and the wave cursor are untouched. Also `theme_words`: the shared
call-out keywords per theme (the keyword fast path brief 28's transcript will feed).
"""
import json
import os

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PATH = os.path.join(REPO, 'data', 'bestiary.json')

LINES = {
    1: ("Slipped, that's all. The water did nothing.", "You drowned."),
    2: ("I'm only damp from the rain, Father.", "The river had you a week."),
    3: ("I was washing my hair in the shallows.", "The weed held you under."),
    4: ("I can swim! I can! Watch!", "You never came up, Nell."),
    5: ("A captain goes down with dignity. Upright.", "You went down screaming."),
    6: ("The suit is perfectly watertight.", "The glass cracked. You filled."),
    7: ("I tied these knots myself. For sport.", "They bound you and threw you over."),
    8: ("Just a spot of laundry by the weir.", "You fell in with the washing."),
    9: ("The lamp's lit. I can see the shore.", "It went out. So did you."),
    10: ("I'm praying, not sinking.", "The undertow took you, Sister."),
    11: ("I'm only stretching my neck.", "You swung."),
    12: ("This veil is the height of fashion.", "It's a hood. They hanged you in it."),
    13: ("The crows are friends of mine.", "They ate your eyes off the gibbet."),
    14: ("I'm the hangman. They don't hang the hangman.", "They did. Your own rope."),
    15: ("Tar keeps the weather off.", "They tarred you to rot slower."),
    16: ("We're twins. We just like rope.", "One drop. Two necks."),
    17: ("I rang the bell. I'm a hero.", "The bell rope had you, little lord."),
    18: ("I'm a candle-maker, I always smell of wax.", "They hanged you for a witch."),
    19: ("I was on leave. Honourable leave.", "You ran. They hanged a deserter."),
    20: ("I make rope. I don't wear it.", "You wore it once."),
    21: ("I'm the doctor. Doctors don't catch it.", "You caught it in a week."),
    22: ("Bit of a rash. It'll pass.", "Plague, Bettie. Buboes."),
    23: ("I carry the dead. I'm not one of them.", "You're on top of the pile."),
    24: ("Just a fever. Warm in here, isn't it?", "You sweated out your life."),
    25: ("My nose is silver because I'm rich.", "Pox ate your nose off."),
    26: ("The rats follow me because I'm their king.", "They gnawed you hollow."),
    27: ("I like a lime bath. Good for the skin.", "They dumped you in the plague pit."),
    28: ("I whip myself for holiness, not fear.", "Scourging never saved you."),
    29: ("Tickle in the throat. Nothing more.", "You coughed your lungs up."),
    30: ("I ring the bell so people come closer.", "Leper. They rang you out of town."),
    31: ("I'm shorter than I look, that's all.", "The train cut you in half."),
    32: ("I'm half asleep, not half gone.", "Sawn in two, Harriet."),
    33: ("I left my head at home. On purpose.", "Cannonball. Your head is in a field."),
    34: ("These stitches are a style.", "You're six men sewn into one."),
    35: ("We're a gang of friends. We hold hands.", "Hands. Just hands. No body."),
    36: ("I sit on the board because I want to.", "The cart took your legs."),
    37: ("It's a magic trick. The audience loved it.", "The box was real. So was the saw."),
    38: ("I'm only quiet. A man of few words.", "Your jaw's in the mine shaft."),
    39: ("I'm just very relaxed.", "Four horses, Quentin. Four ways."),
    40: ("Pegs are sturdier than legs, dear.", "They rotted off first."),
    41: ("I'm scratching for treasure.", "You woke up in the coffin."),
    42: ("Comfiest bed I ever owned.", "They nailed it shut on you breathing."),
    43: ("I'm a gardener. I like dirt.", "They buried you alive, Gideon."),
    44: ("I'm only resting my eyes.", "The pennies were on your eyes."),
    45: ("The roots and I are close.", "You've been under them a hundred years."),
    46: ("A little mud never hurt anyone.", "The bog swallowed you whole."),
    47: ("I dig the graves. I don't lie in them.", "Your own spade, Mungo."),
    48: ("I'm hungry, not dead.", "The maggots are eating you."),
    49: ("I'm in the vault for the cool air.", "They sealed it with you inside."),
    50: ("I'm bones because I'm thin.", "The ossuary has your name on it."),
    51: ("I'm tanned. I fought in the sun.", "You burned, Sam."),
    52: ("I lean on this post for my back.", "They burned you at that stake."),
    53: ("I'm wax. I've always been wax.", "You melted in the fire."),
    54: ("I'm a sweep. Sweeps are sooty.", "You stuck in the flue and cooked."),
    55: ("It's eczema, darling.", "Blisters. You boiled."),
    56: ("I'm hot from the forge, that's all.", "The furnace took you."),
    57: ("Baby's sleeping. Shh.", "The cradle burned. So did you."),
    58: ("I'm a scarecrow. For crows.", "Bonfire night. You were the guy."),
    59: ("My hair's always stood up like this.", "Lightning, Lars."),
    60: ("I'm a potter. A bit fragile.", "The kiln fired you."),
    61: ("I'm on a diet.", "You starved."),
    62: ("Gruel for everyone! Plenty to go round!", "There was none. You starved them and you."),
    63: ("We were winning the siege.", "You ate your boots and died."),
    64: ("I'm hollow because I'm humble.", "Nothing in you but hunger."),
    65: ("Soup's nearly ready.", "There was nothing in the pot."),
    66: ("I saved all this for later.", "It rotted while you starved."),
    67: ("I fiddle for my supper.", "No one paid. You played to death."),
    68: ("My teeth are just loose.", "Scurvy, Tomas."),
    69: ("I'm tall. Tall people are thin.", "You wasted away."),
    70: ("I'm licking crumbs because I like crumbs.", "You died crawling for one."),
    71: ("I'm a teaching aid. Very respected.", "They pinned you open on a table."),
    72: ("I keep my head in a jar for safety.", "A surgeon pickled it."),
    73: ("I took my coat off. It's warm.", "They flayed you."),
    74: ("Just a little air on the brain.", "They drilled your skull."),
    75: ("I only fetch them. I don't end up there.", "The hook got you too, Sly."),
    76: ("I'm full of energy!", "They shocked you dead."),
    77: ("I'm reclining. Like a lady.", "You're a wax anatomy model."),
    78: ("I'm very flexible.", "Your spine snapped."),
    79: ("These are spare parts. I'm a collector.", "You're in the bucket too."),
    80: ("The cage is to keep thieves out.", "They stole you anyway."),
    81: ("I'm not cold. Fingers just come off sometimes.", "You froze, Finn."),
    82: ("I'm hiking. Taking the scenic route.", "You fell in the crevasse."),
    83: ("My eyes are just pale.", "They froze open."),
    84: ("I'm pulling the sledge, aren't I?", "The dogs ate you first."),
    85: ("I glide. It's graceful.", "The glacier has you."),
    86: ("The ice will hold. It always does.", "It didn't, Pip."),
    87: ("A soldier doesn't feel the cold.", "You froze standing guard."),
    88: ("Just a bit of snow.", "The avalanche, Ada."),
    89: ("One more match and I'm warm.", "That was your last match."),
    90: ("I walrus-hunt. I'm the best.", "The walrus won."),
    91: ("I'm the gravedigger, not the grave.", "You are the grave, Gus."),
    92: ("A baron never dies. He retires.", "Bones, Baron. Just bones."),
    93: ("I'm singing, not screaming.", "You screamed yourself dead."),
    94: ("I'm a moose. Moose aren't mummies.", "They wrapped you and buried you."),
    95: ("The gravy is delicious. Have some.", "It's poisoned. You tasted it."),
    96: ("The music's lovely, isn't it?", "Your bones are the pipes."),
    97: ("The moths are my children.", "They ate you to the lace."),
    98: ("God watches over me.", "The plague took you, Holiness."),
    99: ("I'm a tree. Trees don't die.", "They hanged them all from you."),
    100: ("I'm just tired. Giants get tired.", "You fell, giant."),
}

FLIERS = {10, 11, 12, 30, 35, 39, 44, 49, 77, 85, 93, 95, 97, 98}
ARCHERS = {5, 14, 19, 28, 33, 63, 67, 75, 81, 84, 87, 90}

THEME_WORDS = {
    'The Drowned': ['drowned', 'drown', 'water', 'sea', 'river'],
    'The Hanged': ['hanged', 'hung', 'rope', 'noose', 'gallows'],
    'The Plague-Dead': ['plague', 'pox', 'sick', 'disease'],
    'The Dismembered': ['dismembered', 'cut', 'pieces', 'half', 'sawn'],
    'The Buried Alive': ['buried', 'alive', 'coffin', 'grave'],
    'The Burned': ['burned', 'burnt', 'fire', 'stake'],
    'The Starved': ['starved', 'starve', 'hunger', 'hungry'],
    'The Anatomised': ['anatomised', 'dissected', 'specimen', 'surgeon'],
    'The Frozen': ['frozen', 'froze', 'ice', 'cold'],
    'The Grand Dead': ['dead', 'liar', 'bones', 'grave'],
    'Halloween': ['witch', 'coven', 'vegetable', 'pumpkin', 'lantern'],
}

SPECIALS = [
    {
        "id": 101, "name": "Hag Grizelda", "theme": "Halloween", "archetype": "witch",
        "features": ["broomstick_rider", "hooked_nose_wart", "bony_knuckles_through_skin", "weeping_cheek_sore", "glowing_mismatched_eyes"],
        "palette": {"body": "#16231a", "bone": "#d9cfb0", "fluid": "#c8f05a", "accent": "#6e0f12"},
        "movement": {"gait": "broom_hover_arcs", "tell": "banks_into_turns_cackling"},
        "death": "broom_clatters_to_floor_she_shrieks_into_smoke",
        "size": 1.3, "hp": 2, "speed": 1.0, "locomotion": "broom", "flies": True, "archer": False,
        "excuse": "I'm flying solo tonight. My coven's just running late.",
        "callout": "Your coven burned you. Every one of them.",
    },
    {
        "id": 102, "name": "Jack Rot", "theme": "Halloween", "archetype": "lantern",
        "features": ["carved_triangle_eyes", "jagged_grin", "candle_soul_inside", "rot_patches_mould_flecks", "twisted_broken_stem"],
        "palette": {"body": "#d8621a", "bone": "#f2d98a", "fluid": "#ffc23a", "accent": "#3c2410"},
        "movement": {"gait": "candle_lit_hop", "tell": "watches_through_carved_eyes"},
        "death": "guts_and_seeds_burst_candle_soul_rises",
        "size": 0.8, "hp": 2, "speed": 0.9, "locomotion": "hop", "flies": False, "archer": False,
        "excuse": "I'm just a vegetable. Vegetables can't be ghosts.",
        "callout": "Someone carved you a face and you rotted on the step.",
    },
]


def main():
    with open(PATH) as fh:
        d = json.load(fh)
    for r in d['creatures']:
        e, c = LINES[r['id']]
        r['excuse'] = e
        r['callout'] = c
        r['flies'] = r['id'] in FLIERS
        r['archer'] = r['id'] in ARCHERS
        r.setdefault('locomotion', '')
    d['specials'] = SPECIALS
    d['theme_words'] = [{"theme": k, "words": v} for k, v in THEME_WORDS.items()]
    with open(PATH, 'w') as fh:
        # the file's own layout: one record per line, compact
        head = {k: v for k, v in d.items() if k not in ('creatures', 'specials', 'theme_words')}
        fh.write(json.dumps(head, ensure_ascii=False, separators=(',', ':'))[:-1])
        for key in ('creatures', 'specials', 'theme_words'):
            fh.write(f',"{key}":[\n')
            fh.write(',\n'.join(json.dumps(r, ensure_ascii=False, separators=(',', ':')) for r in d[key]))
            fh.write('\n]')
        fh.write('}\n')
    print(f"bestiary: {len(d['creatures'])} creatures with excuse/callout, {len(FLIERS)} fliers, "
          f"{len(ARCHERS)} archers, {len(SPECIALS)} specials")


main()
