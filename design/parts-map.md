# GOLIATH — the parts map (task 3.7)

The bestiary's 503 feature tokens, decomposed into a reusable library of parameterised part
functions in `blender/parts.py`. This file is the single source: `scripts/check-parts.mjs` verifies
it and `blender/build_creatures.py` parses it to build each creature. The bestiary is the spec; this
map is how the spec becomes geometry.

## Grammar

`part(key=value, ...) + part(...)`. Values are numbers, `#rrggbb` colours, palette keys (`body`,
`bone`, `fluid`, `accent`) or bare words. `at=` names a body anchor every base provides (`head`,
`l_eye`, `throat`, `chest`, `belly`, `forearms`, `l_knee`, `fingertips`, ...); `from=`/`to=` name
anchors for things that travel (drips, ropes, guts). A creature's parts run in map order after its
shape parts (`bloat`, `stretch`, `emaciate`, ...), which reshape the base before it is meshed.

## Base families

The 31 archetypes reduce to 15 base meshes in `build_creatures.py`. Proportions per archetype are in
`ARCHETYPES` there.

| base | archetypes |
|---|---|
| figure_stout | seafarer, labourer, craftsman, soldier, giant |
| figure_lean | felon, scholar, performer, wayfarer, charred, buried, specimen |
| figure_gown | goodwife, gentry, frozen_maiden, dinner_lady |
| figure_child | child |
| robed | cleric, crone |
| gaunt | starveling |
| skeletal | skeleton, bone_organ |
| wrapped | wrapped, beast_mummy |
| split_pair | split_body |
| crawler | crawler |
| maggot | infested |
| lump | assemblage |
| mound | grave_mound |
| tree | tree |
| wraith | banshee |

## Part catalogue

<!-- generated from the token map: family, part, built in parts.py, tokens served -->

191 part functions in 20 families. **built** means the function exists: stage 1 (The Drowned) in `blender/parts.py`, stage 2 (ids 11-100, plus the new variants of stage-1 parts) in `blender/parts_themes.py`. All 191 are built.

| family | part | built | tokens served |
|---|---|---|---|
| cloth_damage | breach | yes | 2 |
| cloth_damage | cloth_bite_holes | yes | 1 |
| cloth_damage | cloth_burn | yes | 3 |
| cloth_damage | cloth_open | yes | 1 |
| cloth_damage | cloth_rot_hole | yes | 2 |
| cloth_damage | cloth_shred | yes | 2 |
| cloth_damage | cloth_tear | yes | 3 |
| cloth_damage | patches | yes | 1 |
| garment | skin_drape | yes | 2 |
| creature | cocoon | yes | 1 |
| creature | crab | yes | 1 |
| creature | crow | yes | 2 |
| creature | eel | yes | 1 |
| creature | leech | yes | 1 |
| creature | nest | yes | 2 |
| creature | rodent | yes | 3 |
| creature | swarm | yes | 3 |
| creature | vermin | yes | 7 |
| deform | bark_trunk | yes | 1 |
| deform | bind_limbs | yes | 2 |
| deform | bloat | yes | 3 |
| deform | bulge_stuffing | yes | 2 |
| deform | cave_in | yes | 4 |
| deform | clay_hands | yes | 1 |
| deform | emaciate | yes | 2 |
| deform | finger_stubs | yes | 1 |
| deform | flesh_bulge | yes | 1 |
| deform | fuse | yes | 5 |
| deform | head_tilt | yes | 4 |
| deform | ice_slab | yes | 1 |
| deform | limb_break | yes | 2 |
| deform | melt | yes | 3 |
| deform | mound_shape | yes | 1 |
| deform | pose | yes | 13 |
| deform | segment_rings | yes | 1 |
| deform | skin_fold | yes | 2 |
| deform | slip | yes | 1 |
| deform | slough | yes | 2 |
| deform | squash | yes | 2 |
| deform | stretch | yes | 5 |
| deform | swell | yes | 7 |
| deform | twist | yes | 1 |
| drip_system | drip_system | yes | 19 |
| drip_system | falling_bits | yes | 4 |
| drip_system | fire | yes | 2 |
| drip_system | floor_stain | yes | 2 |
| drip_system | icicles | yes | 5 |
| drip_system | smoke | yes | 6 |
| exposed_bone | animal_part | yes | 4 |
| exposed_bone | bone_mismatch | yes | 1 |
| exposed_bone | bone_segment | yes | 6 |
| exposed_bone | bone_stump | yes | 1 |
| exposed_bone | exposed_ribcage | yes | 3 |
| exposed_bone | exposed_ribs | yes | 3 |
| exposed_bone | exposed_skull | yes | 3 |
| exposed_bone | exposed_spine | yes | 3 |
| exposed_bone | exposed_teeth | yes | 7 |
| exposed_bone | finger_bones | yes | 3 |
| exposed_bone | skull_head | yes | 2 |
| extra_part | carried_body | yes | 4 |
| extra_part | extra_limb | yes | 5 |
| extra_part | finger_legs | yes | 1 |
| extra_part | hand_cluster | yes | 1 |
| extra_part | limb_reattach | yes | 1 |
| extra_part | organ_pipes | yes | 1 |
| extra_part | peg_limb | yes | 1 |
| extra_part | twin | yes | 2 |
| extra_part | wings | yes | 1 |
| eye_variant | coins | yes | 1 |
| eye_variant | eye_variant | yes | 13 |
| eye_variant | eyelids_sealed | yes | 1 |
| face | face_pressed | yes | 1 |
| fluid | fat_bulge | yes | 1 |
| fluid | froth | yes | 2 |
| fluid | packed_fill | yes | 8 |
| garment | apron | yes | 6 |
| garment | bandage | yes | 4 |
| garment | belt | yes | 6 |
| garment | boots | yes | 8 |
| garment | coat | yes | 12 |
| garment | cuirass | yes | 2 |
| garment | diving_helmet | yes | 1 |
| garment | epaulette | yes | 1 |
| garment | gown | yes | 4 |
| garment | harness | yes | 3 |
| garment | headwear | yes | 12 |
| garment | hood | yes | 2 |
| garment | mask | yes | 2 |
| garment | necklace | yes | 2 |
| garment | ring | yes | 2 |
| garment | robe | yes | 1 |
| garment | ruff | yes | 2 |
| garment | shawl | yes | 2 |
| garment | shroud | yes | 2 |
| garment | spectacles | yes | 3 |
| garment | veil | yes | 2 |
| garment | wig | yes | 2 |
| garment | yoke | yes | 2 |
| hair | beard | yes | 4 |
| hair | hair_long | yes | 11 |
| hair | hair_patch | yes | 4 |
| missing_part | amputate | yes | 5 |
| missing_part | dangling_jaw | yes | 1 |
| missing_part | detach_head | yes | 1 |
| missing_part | empty_socket | yes | 5 |
| missing_part | eyes_none | yes | 1 |
| missing_part | halve | yes | 2 |
| missing_part | missing_part | yes | 8 |
| missing_part | stump | yes | 5 |
| missing_part | swap_limb | yes | 1 |
| mouth_variant | mouth_object | yes | 2 |
| mouth_variant | mouth_variant | yes | 5 |
| mouth_variant | prosthetic_nose | yes | 1 |
| mouth_variant | tongue_out | yes | 4 |
| organ | bellows | yes | 1 |
| organ | gut_coils | yes | 4 |
| organ | hatch | yes | 1 |
| organ | inner_light | yes | 1 |
| organ | organ_out | yes | 2 |
| organ | organ_set | yes | 2 |
| organ | tendons | yes | 2 |
| overgrowth | crust | yes | 6 |
| overgrowth | mould | yes | 3 |
| overgrowth | overgrowth | yes | 3 |
| overgrowth | roots | yes | 4 |
| prop | blade | yes | 3 |
| prop | bouquet | yes | 1 |
| prop | bow | yes | 1 |
| prop | brush | yes | 1 |
| prop | candle | yes | 2 |
| prop | cart | yes | 2 |
| prop | coffin | yes | 2 |
| prop | crank | yes | 1 |
| prop | doll | yes | 1 |
| prop | handkerchief | yes | 1 |
| prop | headstone | yes | 1 |
| prop | jar | yes | 3 |
| prop | ladder | yes | 1 |
| prop | ladle | yes | 3 |
| prop | lantern | yes | 2 |
| prop | rockets | yes | 1 |
| prop | sack | yes | 1 |
| prop | scourge | yes | 1 |
| prop | spade | yes | 2 |
| prop | staff | yes | 3 |
| prop | stake | yes | 1 |
| prop | tool | yes | 3 |
| prop | trap | yes | 2 |
| prop | vessel | yes | 3 |
| prosthetic | arrows | yes | 2 |
| prosthetic | cage | yes | 1 |
| prosthetic | chain | yes | 3 |
| prosthetic | electrode | yes | 1 |
| prosthetic | embedded_bits | yes | 5 |
| prosthetic | hanging_object | yes | 2 |
| prosthetic | hook | yes | 2 |
| prosthetic | impaled | yes | 6 |
| prosthetic | nails | yes | 4 |
| prosthetic | net_wrap | yes | 1 |
| prosthetic | noose | yes | 7 |
| prosthetic | padlock | yes | 1 |
| prosthetic | pins | yes | 4 |
| prosthetic | rope | yes | 8 |
| prosthetic | sign | yes | 4 |
| prosthetic | stitches | yes | 3 |
| skin | skin_texture | yes | 6 |
| stain | coat_fluid | yes | 3 |
| stain | crackle | yes | 7 |
| stain | flush | yes | 8 |
| stain | frost | yes | 7 |
| stain | limb_tint | yes | 1 |
| stain | mark | yes | 5 |
| stain | sheen | yes | 3 |
| stain | stain | yes | 19 |
| stain | translucent_skin | yes | 3 |
| wound | bite_marks | yes | 4 |
| wound | blisters | yes | 9 |
| wound | burn | yes | 8 |
| wound | cross_section | yes | 2 |
| wound | flay | yes | 2 |
| wound | gash | yes | 6 |
| wound | gill_slits | yes | 1 |
| wound | groove | yes | 5 |
| wound | missing_rib | yes | 1 |
| wound | necrosis | yes | 5 |
| wound | raw_patch | yes | 5 |
| wound | skin_peel | yes | 2 |
| wound | skin_split | yes | 4 |
| wound | weeping_wound | yes | 6 |
| wound | wound_crater | yes | 3 |
| wound | wound_hole | yes | 6 |

## Token map

<!-- one row per token; the checker requires every bestiary token exactly once -->

| id | token | parts |
|---|---|---|
| 1 | `bloated_body_double_size` | bloat(factor=1.9) |
| 1 | `split_skin_forearms` | skin_split(at=forearms, count=3, length=0.11) |
| 1 | `fat_bulging_through_splits` | fat_bulge(at=forearms, colour=#f2e7b5) |
| 1 | `crab_in_left_eye_socket` | empty_socket(side=l) + crab(at=l_eye, colour=accent) |
| 1 | `swollen_tongue_to_chin` | tongue_out(length=0.09, swell=1.8, colour=#7a3b4a) |
| 2 | `hood_rotted_open_one_side` | hood(kind=cowl) + cloth_rot_hole(at=hood_l, size=0.11) |
| 2 | `skull_grown_with_kelp` | skull_head() + overgrowth(kind=kelp, at=head, density=high, colour=accent) |
| 2 | `three_ribs_through_habit` | exposed_ribs(count=3, at=chest, through=cloth) |
| 2 | `missing_fourth_rib_gap` | missing_rib(index=4) |
| 2 | `gap_weeping_black_to_knees` | weeping_wound(at=rib_gap, fluid=fluid) + drip_system(from=rib_gap, to=knees, kind=sheet, fluid=fluid) |
| 2 | `elbow_stump_splintered_bone` | amputate(at=r_elbow) + bone_stump(at=r_elbow, splinters=4) |
| 3 | `weed_hair_to_ground` | hair_long(kind=weed, length=ground, colour=#1f4a24) |
| 3 | `ragged_hole_below_ribs` | wound_hole(at=belly, radius=0.075, ragged=1) |
| 3 | `three_eels_hanging_from_hole` | eel(count=3, at=wound_hole, colour=accent) |
| 3 | `fish_eaten_apron_pocket` | apron(colour=#8a7a5c) + cloth_bite_holes(at=apron_pocket, count=6) |
| 4 | `bath_wrinkled_white_skin` | skin_texture(kind=wrinkle, colour=body) |
| 4 | `cheek_skin_peeling_in_sheets` | skin_peel(at=cheeks, sheets=4) |
| 4 | `raw_pink_under_peel` | raw_patch(at=cheeks, colour=accent) |
| 4 | `barnacle_crusted_shins` | crust(kind=barnacle, at=shins, colour=#9a8a5a) |
| 4 | `sleeves_streaming_water` | drip_system(from=wrists, kind=stream, fluid=fluid) |
| 5 | `six_throat_gills` | gill_slits(count=6, at=throat) |
| 5 | `pink_froth_from_gills` | froth(at=throat, colour=fluid) |
| 5 | `ribcage_picked_clean_under_coat` | cloth_open(at=chest, width=0.15) + exposed_ribcage(clean=1) |
| 5 | `hook_through_lower_lip` | hook(at=lower_lip, size=0.05) |
| 5 | `snapped_line_trailing` | rope(kind=line, from=lower_lip, length=0.55, end=snapped) |
| 5 | `buttoned_naval_coat` | coat(kind=naval, buttons=8, trim=accent) |
| 6 | `cracked_brass_diving_helmet` | diving_helmet(colour=accent, crack=1) |
| 6 | `face_pressed_to_glass` | face_pressed(at=helmet_glass, colour=fluid) |
| 6 | `white_drowned_eyes` | eye_variant(kind=milky) |
| 6 | `torn_knee_bone_showing` | cloth_tear(at=l_knee) + bone_segment(at=l_knee) |
| 6 | `water_pouring_from_knee` | drip_system(from=l_knee, kind=pour, fluid=#6a7a70) |
| 7 | `net_cut_deep_into_flesh` | net_wrap(cell=0.075, depth=0.012, colour=accent) |
| 7 | `flesh_bulging_in_diamonds` | flesh_bulge(pattern=net) |
| 7 | `cork_float_from_ear` | hanging_object(kind=cork_float, at=l_ear) |
| 7 | `legs_bound_together` | bind_limbs(at=legs, kind=rope) |
| 7 | `net_cuts_weeping_red` | drip_system(from=net, kind=bead, count=14, fluid=fluid) |
| 8 | `washboard_driven_through_chest` | impaled(kind=washboard, at=chest) |
| 8 | `grey_scum_in_ridges` | stain(kind=scum, at=washboard, colour=#8f8f86) |
| 8 | `sloughed_soft_fingertips` | slough(at=fingertips) |
| 8 | `bare_finger_bones` | finger_bones(at=hands, count=8) |
| 8 | `suds_foaming_from_mouth` | froth(at=mouth, colour=fluid) |
| 9 | `lamp_glowing_in_stomach` | inner_light(at=belly, colour=accent, power=40) |
| 9 | `guts_backlit_through_belly` | translucent_skin(at=belly) + gut_coils(at=belly) |
| 9 | `mouth_leaking_lamp_oil` | drip_system(from=mouth, kind=ooze, fluid=fluid) |
| 9 | `beard_fused_into_dripping_rope` | beard(kind=rope, length=0.3) + drip_system(from=beard_tip, kind=ooze, fluid=fluid) |
| 10 | `silt_filled_veil_dragging` | veil(kind=nun, trail=0.35) + packed_fill(at=veil_trail, kind=silt) |
| 10 | `face_gone_below_nose` | missing_part(at=lower_face) |
| 10 | `jaw_hanging_on_one_tendon` | dangling_jaw(tendons=1) |
| 10 | `blood_fat_leeches_on_neck` | leech(count=7, at=neck, colour=fluid) |
| 11 | `neck_stretched_one_foot` | stretch(at=neck, length=0.3) |
| 11 | `noose_still_on_neck` | noose(at=neck) |
| 11 | `black_tongue_out` | tongue_out(length=0.06, colour=#151012) |
| 11 | `toes_pointed_never_touching` | pose(feet=pointed, hover=0.12) |
| 11 | `rope_end_frayed_above_head` | rope(from=neck, to=above_head, end=frayed) |
| 12 | `wedding_veil_twisted_into_noose` | veil(kind=bridal) + noose(at=neck, material=lace) |
| 12 | `purple_swollen_face` | swell(at=face, factor=1.3) + flush(at=face, colour=#6a2a5a) |
| 12 | `bulging_red_eyes` | eye_variant(kind=bulging, colour=#c01818) |
| 12 | `neck_broken_head_on_shoulder` | head_tilt(angle=80, drop=0.08) |
| 12 | `bouquet_of_finger_bones` | bouquet(kind=finger_bones) |
| 13 | `eyes_pecked_out_sockets` | empty_socket(side=both, ragged=1) |
| 13 | `cheeks_pecked_open_teeth_showing` | wound_hole(at=cheeks, radius=0.025) + exposed_teeth(at=cheeks) |
| 13 | `crow_nesting_in_ribcage` | exposed_ribcage(open=1) + nest(at=ribcage) + crow(at=ribcage) |
| 13 | `shirt_torn_to_ribbons` | cloth_shred(at=torso, strips=12) |
| 13 | `bird_droppings_streaking_shoulders` | stain(kind=droppings, at=shoulders, colour=#e8e8dc) |
| 14 | `black_executioner_hood` | hood(kind=executioner, colour=#0e0e0e) |
| 14 | `rope_burn_groove_around_neck` | groove(at=neck, kind=rope_burn, colour=#8a2a20) |
| 14 | `rope_coil_over_shoulder` | rope(kind=coil, at=l_shoulder) |
| 14 | `raw_red_palms` | raw_patch(at=palms, colour=#b02020) |
| 14 | `belly_split_under_leather_apron` | apron(kind=leather) + gash(at=belly, length=0.2, fluid=fluid) |
| 15 | `whole_body_tar_coated` | coat_fluid(kind=tar, colour=#0a0806, gloss=1) |
| 15 | `tar_cracks_showing_pink_meat` | crackle(at=body, kind=crust, under=#c86a70) |
| 15 | `tar_dripping_in_strands` | drip_system(from=body, kind=strand, fluid=#0a0806) |
| 15 | `iron_chains_on_wrists` | chain(at=wrists, links=8) |
| 15 | `tar_sealed_eyelids` | eyelids_sealed(material=tar) |
| 16 | `two_bodies_back_to_back` | twin(layout=back_to_back) |
| 16 | `one_noose_shared_by_two_necks` | noose(at=neck, span=twin) |
| 16 | `four_legs_two_facing_each_way` | extra_limb(kind=leg, count=2, facing=back) |
| 16 | `heads_knocking_together` | head_tilt(angle=25, toward=twin) |
| 16 | `shared_rope_burn_weeping` | groove(at=neck, kind=rope_burn) + weeping_wound(at=neck, fluid=fluid) |
| 17 | `page_boy_velvet_doublet` | coat(kind=doublet, trim=accent) |
| 17 | `bell_rope_around_neck` | rope(from=neck, to=above_head, end=tied) |
| 17 | `bell_clapper_in_mouth` | mouth_object(kind=bell_clapper) |
| 17 | `neck_bruised_green_black` | flush(kind=bruise, at=neck, colour=#2a3a1a) |
| 17 | `shoes_on_wrong_feet` | boots(kind=buckle_shoes, swap=1) |
| 18 | `neck_broken_head_sideways` | head_tilt(angle=90) |
| 18 | `fingers_burned_to_candle_stubs` | finger_stubs(kind=candle, length=0.3) |
| 18 | `wax_dripping_from_fingers` | drip_system(from=fingertips, kind=wax, fluid=#e8dcb0) |
| 18 | `witch_brand_weeping_on_forehead` | mark(kind=brand, at=forehead, sigil=cross) + weeping_wound(at=forehead, fluid=fluid) |
| 18 | `shawl_singed_at_hem` | shawl() + cloth_burn(at=shawl_hem) |
| 19 | `belt_noose_buckle_at_throat` | noose(at=neck, material=leather, buckle=1) |
| 19 | `musket_ball_holes_in_tunic` | wound_hole(kind=bullet_holes, count=5, at=chest) |
| 19 | `bare_feet_swollen_black` | swell(at=feet, factor=1.5) + flush(at=feet, colour=#151015) |
| 19 | `purple_pooled_blood_hands` | flush(at=hands, colour=#4a1a4a) |
| 19 | `one_epaulette_torn_off` | epaulette(side=r) + cloth_tear(at=l_shoulder) |
| 20 | `hair_braided_into_full_length_noose` | hair_long(kind=braid, length=ground) + noose(at=neck, material=hair) |
| 20 | `spiral_rope_burns_whole_body` | groove(at=body, kind=spiral, colour=#9a3020) |
| 20 | `eyes_bulging_on_stalks` | eye_variant(kind=stalks, length=0.05) |
| 20 | `hands_spinning_hair_into_rope` | pose(arms=spinning) + rope(from=hands, to=hair, end=spun) |
| 21 | `cracked_plague_beak_mask` | mask(kind=beak_mask, crack=1) |
| 21 | `rotting_face_through_crack` | necrosis(kind=rot, at=face, colour=#4a5a2a) |
| 21 | `herbs_and_maggots_spilling_from_beak` | falling_bits(from=beak, kind=herbs) + vermin(kind=maggots, at=beak, count=20) |
| 21 | `buboes_on_neck` | blisters(kind=bubo, at=neck, count=4, size=0.025) |
| 21 | `waxed_leather_coat_split` | coat(kind=greatcoat, sheen=wax) + cloth_tear(at=back, length=0.3) |
| 22 | `apple_sized_armpit_buboes` | blisters(kind=bubo, at=armpits, count=2, size=0.05) |
| 22 | `one_burst_bubo_oozing` | blisters(kind=bubo, at=l_armpit, burst=1) + drip_system(from=l_armpit, kind=ooze, fluid=fluid) |
| 22 | `black_necrotic_fingertips` | necrosis(at=fingertips, colour=#0a0a0a) |
| 22 | `neck_glands_swollen` | swell(at=neck, factor=1.35) |
| 22 | `stained_bonnet` | headwear(kind=bonnet) + stain(kind=sweat, at=bonnet) |
| 23 | `three_corpses_tied_on_back` | carried_body(count=3, at=back) |
| 23 | `back_rotted_together_with_corpses` | fuse(at=back, with=carried_body) |
| 23 | `dangling_dead_arms_swinging` | extra_limb(kind=arm, count=4, at=back, hang=1) |
| 23 | `rope_harness_over_shoulders` | harness(at=shoulders, kind=rope) |
| 23 | `flies_cloud_over_load` | swarm(kind=fly, at=back, count=60) |
| 24 | `skin_slick_pouring_sweat` | sheen(kind=wet, at=body) + drip_system(from=body, kind=sweat, fluid=fluid) |
| 24 | `cheek_flesh_sliding_off_bone` | slough(at=cheeks, drop=0.04) + exposed_skull(region=cheek) |
| 24 | `sodden_nightgown` | gown(kind=nightgown, wet=1) |
| 24 | `fever_red_eyes` | eye_variant(kind=bloodshot, colour=#d02020) |
| 24 | `hair_plastered_flat` | hair_patch(kind=plastered, wet=1) |
| 25 | `face_carpeted_with_pustules` | blisters(kind=pustule, at=face, count=80) |
| 25 | `burst_pustules_crusting` | blisters(kind=pustule, at=face, burst=1) + crust(kind=scab, at=face) |
| 25 | `rotted_off_nose` | missing_part(at=nose) |
| 25 | `silver_nose_on_ribbon` | prosthetic_nose(material=silver) |
| 25 | `powdered_periwig` | wig(kind=periwig) |
| 26 | `rat_king_knotted_into_hair` | rodent(kind=rat, count=6, at=scalp, knot=1) |
| 26 | `ankles_gnawed_to_bone` | bite_marks(at=ankles, deep=1) + bone_segment(at=ankles) |
| 26 | `rat_bite_holes_in_calves` | bite_marks(at=calves, count=6) |
| 26 | `dead_rats_on_belt` | belt() + rodent(kind=rat, count=4, at=belt, hang=1) |
| 26 | `cage_trap_in_hand` | trap(kind=cage, at=r_hand) |
| 27 | `quicklime_burned_white_skin` | burn(at=body, kind=chemical, colour=#ecebe2) |
| 27 | `skin_cracking_in_plates` | crackle(at=body, kind=plate) |
| 27 | `strangers_arm_fused_to_side` | extra_limb(kind=arm, count=1, at=l_side, fuse=1) |
| 27 | `lime_powder_falling` | falling_bits(kind=powder, colour=#f0f0e8) |
| 27 | `eyes_burned_milky` | eye_variant(kind=milky, burned=1) |
| 28 | `back_whipped_to_ribbons` | gash(kind=lashes, at=back, count=14) |
| 28 | `spine_exposed_through_lashes` | exposed_spine(at=back) |
| 28 | `knotted_scourge_in_hand` | scourge(at=r_hand) |
| 28 | `blood_soaked_loincloth` | apron(kind=loincloth) + stain(kind=blood, at=loincloth, colour=fluid) |
| 28 | `ash_cross_on_brow` | mark(at=forehead, sigil=cross, colour=#3a3a3a) |
| 29 | `lungs_coughed_halfway_out_mouth` | mouth_variant(kind=gaping) + organ_out(kind=lung, from=mouth, length=0.12) |
| 29 | `grey_sponge_lung_hanging` | skin_texture(target=lung, kind=sponge, colour=#8f8a86) |
| 29 | `ink_stained_fingers` | stain(kind=ink, at=fingers, colour=#141a3a) |
| 29 | `bloodied_handkerchief` | handkerchief(at=l_hand) + stain(kind=blood, at=handkerchief, colour=fluid) |
| 29 | `sunken_chest_cavity` | cave_in(at=chest, depth=0.05) |
| 30 | `bandaged_head_and_hands` | bandage(at=head) + bandage(at=hands) |
| 30 | `fingers_missing_under_wraps` | missing_part(at=fingers, count=5) |
| 30 | `half_face_eaten_away` | wound_crater(at=face_l, depth=0.03) + exposed_skull(region=face_l) |
| 30 | `leper_clapper_in_hand` | tool(kind=clapper, at=r_hand) |
| 30 | `bandages_stained_through` | stain(kind=seep, at=bandage, colour=fluid) |
| 31 | `no_legs_torso_only` | amputate(at=hips) |
| 31 | `intestines_dragging_as_tail` | gut_coils(from=hips, length=0.7, drag=1) |
| 31 | `knuckles_worn_bloody` | raw_patch(at=knuckles, colour=fluid) |
| 31 | `hip_stumps_ragged` | stump(at=hips, ragged=1) |
| 31 | `blood_smear_trail` | floor_stain(kind=smear, length=0.8, colour=fluid) |
| 32 | `split_vertically_left_half_only` | halve(keep=l) |
| 32 | `open_cross_section_organs` | cross_section(at=torso, kind=organs) |
| 32 | `half_skull_brain_visible` | cross_section(at=head, kind=brain) |
| 32 | `single_leg_hopping` | pose(legs=hop) |
| 32 | `half_dress_hanging` | gown(kind=dress, cut=half) |
| 33 | `head_carried_under_arm` | detach_head(carry=l_arm) |
| 33 | `neck_stump_spurting_rhythm` | stump(at=neck) + drip_system(kind=spurt, at=neck, fluid=fluid) |
| 33 | `eyes_rolling_in_carried_head` | eye_variant(kind=rolled) |
| 33 | `bloodied_cuirass_collar` | cuirass() + stain(kind=blood, at=collar, colour=fluid) |
| 33 | `plumed_helmet_on_carried_head` | headwear(kind=plumed_helmet, at=carried_head) |
| 34 | `mismatched_skin_tone_limbs` | limb_tint(count=3, colours=varied) |
| 34 | `one_arm_longer_than_other` | stretch(at=r_arm, length=0.25) |
| 34 | `coarse_black_stitches_leaking` | stitches(at=seams, colour=#0a0a0a) + weeping_wound(at=seams, fluid=fluid) |
| 34 | `different_coloured_eyes` | eye_variant(kind=odd, colour=#3a7ac0) |
| 34 | `patched_scalp_two_hair_colours` | hair_patch(kind=patched, colours=2) + stitches(at=scalp) |
| 35 | `ball_of_severed_hands_fused_at_wrists` | hand_cluster(count=14) |
| 35 | `fingers_used_as_legs` | finger_legs(count=8) |
| 35 | `wedding_ring_on_one_finger` | ring(at=finger, material=gold) |
| 35 | `raw_wrist_ends_in_centre` | stump(at=core, count=6) |
| 35 | `dirty_broken_nails` | nails(kind=broken, colour=#5a4a30) |
| 36 | `wheeled_cart_board` | cart(kind=cart_board, wheels=4) |
| 36 | `legs_gone_at_hip` | amputate(at=hips) |
| 36 | `knuckles_worn_to_bone` | bone_segment(at=knuckles) |
| 36 | `tin_cup_tied_to_neck` | hanging_object(kind=tin_cup, at=neck) |
| 36 | `sores_on_seat_of_stumps` | wound_crater(kind=sores, at=hip_stumps, count=6) |
| 37 | `sawn_in_half_at_waist` | halve(cut=waist) |
| 37 | `upper_half_walking_on_hands` | pose(arms=walk_on_hands) |
| 37 | `lower_half_walking_separately` | twin(layout=lower_half, offset=0.5) |
| 37 | `stretched_gut_linking_halves` | gut_coils(from=waist, to=lower_half, taut=1) |
| 37 | `sequined_costume_bloodied` | coat(kind=sequin_costume) + stain(kind=blood, at=waist, colour=fluid) |
| 38 | `lower_jaw_blown_off` | missing_part(at=jaw) |
| 38 | `tongue_hanging_free` | tongue_out(length=0.1, free=1) |
| 38 | `three_fingers_missing_right_hand` | missing_part(at=r_fingers, count=3) |
| 38 | `candle_on_hard_hat` | headwear(kind=miner_hat) + candle(at=hat) |
| 38 | `coal_dust_in_wounds` | stain(kind=coal, at=wounds, colour=#0d0d0d) |
| 39 | `four_limbs_tied_on_with_rope` | limb_reattach(count=4, kind=rope) |
| 39 | `limbs_swinging_independently` | pose(limbs=dangle) |
| 39 | `cross_cut_torso_x_scar` | gash(at=torso, shape=x, length=0.3) |
| 39 | `wrists_rope_cut_to_bone` | groove(at=wrists, kind=rope, deep=1) + bone_segment(at=wrists) |
| 39 | `traitor_placard_on_chest` | sign(at=chest, text=TRAITOR, material=wood) |
| 40 | `three_wooden_peg_limbs` | peg_limb(count=3) |
| 40 | `maggots_in_peg_sockets` | vermin(kind=maggots, at=peg_joints, count=15) |
| 40 | `one_flesh_arm_remaining` | emaciate(kind=withered, at=l_arm, factor=0.6) |
| 40 | `nails_hammered_through_skin_into_pegs` | pins(kind=nail, at=peg_joints, count=9) |
| 40 | `shawl_pinned_with_bone` | shawl() + pins(kind=bone, at=chest, count=1) |
| 41 | `fingernails_torn_off` | nails(kind=torn) |
| 41 | `fingertips_scraped_to_bone` | finger_bones(at=fingertips, count=10, length=0.3) |
| 41 | `coffin_splinters_in_hair` | embedded_bits(kind=splinters, at=scalp, count=10) |
| 41 | `burial_shroud_torn` | shroud(torn=1) |
| 41 | `mouth_frozen_mid_scream` | mouth_variant(kind=scream) |
| 42 | `wearing_upright_coffin_as_shell` | coffin(kind=shell) |
| 42 | `face_through_broken_lid` | breach(target=coffin, at=face) |
| 42 | `legs_through_coffin_bottom` | breach(target=coffin, at=feet) |
| 42 | `coffin_nails_through_shoulders` | pins(kind=nail, at=shoulders, count=4) |
| 42 | `brass_nameplate_misspelled` | sign(at=coffin, text=HERBET, material=brass) |
| 43 | `mouth_packed_with_soil` | packed_fill(at=mouth, kind=soil) |
| 43 | `worms_in_nostrils` | vermin(kind=worms, at=nose, count=4) |
| 43 | `eye_sockets_full_of_earth` | empty_socket(side=both) + packed_fill(at=eyes, kind=soil) |
| 43 | `clay_caked_to_waist` | coat_fluid(kind=clay, to=waist, colour=#7a5a3a) |
| 43 | `spits_dirt_clods` | falling_bits(from=mouth, kind=clods) |
| 44 | `pennies_on_eyes` | coins(at=eyes, material=copper) |
| 44 | `jaw_tied_with_cloth` | bandage(at=jaw, kind=tie) |
| 44 | `sunken_cheeks` | cave_in(at=cheeks, depth=0.015) |
| 44 | `belly_stitched_after_embalming` | stitches(at=belly, kind=y_incision) |
| 44 | `arms_crossed_on_chest` | pose(arms=crossed) |
| 45 | `tree_roots_through_ribs` | roots(at=ribs, count=5) |
| 45 | `root_out_of_mouth` | roots(at=mouth, count=1) |
| 45 | `root_through_eye_socket` | empty_socket(side=r) + roots(at=r_eye, count=1) |
| 45 | `soil_clods_in_roots` | embedded_bits(kind=clods, at=roots, count=10) |
| 45 | `bark_grown_over_skin_patches` | overgrowth(kind=bark, at=body, density=low) |
| 46 | `tanned_leather_skin` | skin_texture(kind=leather, colour=body) |
| 46 | `hair_dyed_red_by_peat` | hair_long(kind=strands, length=shoulder, colour=#a0401a) |
| 46 | `skull_flattened_by_peat` | squash(at=head, factor=0.6) |
| 46 | `leather_cord_around_throat` | noose(at=neck, kind=garotte, material=leather) |
| 46 | `fingernails_perfectly_preserved` | nails(kind=preserved) |
| 47 | `spade_blade_cleaving_skull` | impaled(kind=spade, at=head) |
| 47 | `dirt_packed_in_skull_wound` | packed_fill(at=head_wound, kind=soil) |
| 47 | `lantern_in_hand` | lantern(at=l_hand) |
| 47 | `gravediggers_waistcoat` | coat(kind=waistcoat) |
| 47 | `boots_full_of_grave_water` | boots(kind=work) + drip_system(from=boots, kind=overflow, fluid=fluid) |
| 48 | `skin_squirming_with_maggots` | vermin(kind=maggots, at=body, count=200) |
| 48 | `bloated_white_segmented_body` | bloat(factor=1.6) + segment_rings(count=8) |
| 48 | `maggots_dropping_from_ears` | vermin(kind=maggots, at=ears, count=12, falling=1) |
| 48 | `no_visible_eyes` | eyes_none() |
| 48 | `limbs_shrunk_to_nubs` | stretch(kind=shrink, factor=0.25) |
| 49 | `towering_powdered_wig_mouse_nest` | wig(kind=tower, height=0.5) + nest(at=wig) |
| 49 | `mice_peering_from_wig` | rodent(kind=mouse, count=4, at=wig) |
| 49 | `grey_green_mould_skin` | mould(at=body, colour=#7a8a6a) |
| 49 | `gown_train_shredded_by_rats` | gown(train=0.6) + cloth_shred(at=train, strips=9) |
| 49 | `beauty_spot_rotted_into_hole` | wound_hole(at=l_cheek, radius=0.012) |
| 50 | `skeleton_of_mismatched_bones` | bone_mismatch(jitter=0.3) |
| 50 | `two_left_feet` | swap_limb(at=r_foot, with=l_foot) |
| 50 | `dog_ribcage_in_place_of_his_own` | animal_part(kind=dog_ribcage, at=chest) |
| 50 | `choir_ruff_collar` | ruff(kind=choir) |
| 50 | `wired_jaw` | rope(kind=wire, at=jaw) |
| 51 | `charred_black_crust_skin` | burn(at=body, kind=char, colour=#120c0a) |
| 51 | `crust_cracks_glowing_red_meat` | crackle(at=body, kind=glow, under=#ff3a10) |
| 51 | `smoke_rising_from_shoulders` | smoke(at=shoulders) |
| 51 | `fists_curled_boxer_pose` | pose(arms=boxer) |
| 51 | `lips_burned_away_teeth_bared` | missing_part(at=lips) + exposed_teeth(at=mouth) |
| 52 | `burning_stake_lashed_to_back` | stake(at=back) + bind_limbs(at=torso, kind=rope) + fire(at=stake_top) |
| 52 | `hair_still_on_fire` | fire(at=scalp) |
| 52 | `skin_bubbling_with_blisters` | blisters(at=body, count=60) |
| 52 | `chain_across_chest` | chain(at=chest, links=14) |
| 52 | `feet_charred_to_bone` | burn(at=feet, kind=char) + bone_segment(at=feet) |
| 53 | `melted_wax_face_sliding` | melt(at=face, drop=0.05) |
| 53 | `glass_eyes_slipping_down_cheeks` | eye_variant(kind=glass, drop=0.04) |
| 53 | `wick_in_top_of_skull` | candle(at=crown, kind=wick) |
| 53 | `real_teeth_set_in_wax` | exposed_teeth(at=mouth, set_in=wax) |
| 53 | `drips_pooling_at_feet` | floor_stain(kind=pool, colour=#e8dcb0) |
| 54 | `soot_black_from_head_to_toe` | stain(kind=soot, at=body, colour=#141414) |
| 54 | `feet_burned_raw` | raw_patch(at=feet) |
| 54 | `knees_scabbed_from_flues` | crust(kind=scab, at=knees) |
| 54 | `sweeps_brush_on_shoulder` | brush(kind=sweep, at=r_shoulder) |
| 54 | `coughing_black_soot` | smoke(at=mouth, colour=#0a0a0a) |
| 55 | `body_covered_in_fluid_blisters` | blisters(at=body, count=40, size=0.04) |
| 55 | `blisters_wobbling_as_he_moves` | blisters(at=belly, count=6, size=0.07, translucent=1, sag=1) |
| 55 | `waistcoat_buttons_popping` | coat(kind=waistcoat, strain=1, buttons_popped=3) |
| 55 | `scalded_bald_head` | burn(at=scalp, kind=scald) |
| 55 | `gravy_ladle_in_hand` | ladle(at=r_hand, size=0.3) |
| 56 | `arm_melted_into_hammer` | melt(at=r_hand) + tool(kind=hammer, at=r_hand, fused=1) |
| 56 | `leather_apron_burned_into_chest` | apron(kind=leather) + fuse(at=chest, with=apron) |
| 56 | `forearm_skin_peeled_in_sheets` | skin_peel(at=forearms, sheets=5) |
| 56 | `beard_singed_to_stubble` | beard(kind=stubble, singed=1) |
| 56 | `glowing_slag_in_boots` | boots() + packed_fill(at=boots, kind=slag, glow=1) |
| 57 | `half_face_burned_to_skull` | burn(at=face_l, kind=char) + exposed_skull(region=face_l) |
| 57 | `clutching_smouldering_rag_doll` | doll(kind=rag, at=hands) + smoke(at=doll) |
| 57 | `nightdress_burned_to_ribs` | gown(kind=nightgown) + cloth_burn(at=torso, to=ribs) + exposed_ribs(count=4) |
| 57 | `scorched_hair_one_side` | hair_long(kind=strands, length=shoulder, side=r) + burn(at=scalp_l, kind=singe) |
| 57 | `weeping_burn_blisters_on_arm` | blisters(at=l_arm, count=12) + weeping_wound(at=l_arm, fluid=fluid) |
| 58 | `straw_stuffed_into_wounds` | embedded_bits(kind=straw, at=wounds, count=12) |
| 58 | `grinning_papier_mache_mask` | mask(kind=grin) |
| 58 | `mask_slipping_showing_real_face` | slip(target=mask, drop=0.04) |
| 58 | `burned_rag_clothes` | coat(kind=rags) + cloth_burn(at=rags) |
| 58 | `firework_rockets_in_belt` | belt() + rockets(count=4, at=belt) |
| 59 | `lichtenberg_fern_scars` | mark(kind=fern_scar, at=body) |
| 59 | `hair_standing_on_end` | hair_long(kind=spikes, count=40) |
| 59 | `boots_blown_off_feet` | boots(kind=blown_apart) |
| 59 | `smoking_crook_in_hand` | staff(kind=crook, at=r_hand) + smoke(at=staff) |
| 59 | `exit_burn_in_sole` | wound_crater(at=l_sole, depth=0.02, burned=1) |
| 60 | `skin_glazed_and_crackled` | sheen(kind=glaze, at=body) + crackle(at=body, kind=craquelure) |
| 60 | `glaze_drips_frozen_on_chin` | drip_system(from=chin, kind=frozen, fluid=glaze) |
| 60 | `hollow_fired_clay_hands` | clay_hands(hollow=1) |
| 60 | `cracks_showing_baked_meat` | crackle(at=body, kind=deep, under=#7a3a20) |
| 60 | `potters_smock_fused_on` | coat(kind=smock) + fuse(at=torso, with=smock) |
| 61 | `paper_thin_skin_over_bones` | emaciate(factor=0.5) + translucent_skin(at=body) |
| 61 | `every_rib_visible` | exposed_ribs(count=12, mode=relief) |
| 61 | `gnawing_his_own_hand` | pose(arms=hand_to_mouth) |
| 61 | `fingers_gnawed_to_knuckle` | missing_part(at=l_fingers) + bite_marks(at=l_hand) |
| 61 | `eyes_sunk_deep_in_skull` | eye_variant(kind=sunken) |
| 62 | `empty_bowl_held_out` | vessel(kind=bowl, at=hands) + pose(arms=offer) |
| 62 | `toothless_bleeding_gums` | mouth_variant(kind=toothless) + drip_system(from=mouth, fluid=fluid) |
| 62 | `keys_on_waist_chain` | chain(at=waist) + chain(kind=keys, count=6) |
| 62 | `apron_with_grey_porridge_crust` | apron() + crust(kind=porridge, at=apron) |
| 62 | `neck_wattle_hanging_empty` | skin_fold(at=neck, count=3) |
| 63 | `rat_tail_hanging_from_mouth` | mouth_object(kind=rat_tail) |
| 63 | `chewed_boot_leather_shoes` | boots(kind=chewed) |
| 63 | `cheeks_hollowed_to_teeth` | cave_in(at=cheeks, depth=0.025) + exposed_teeth(at=cheeks) |
| 63 | `rusted_breastplate_too_big` | cuirass(fit=loose, rust=1) |
| 63 | `belt_cinched_to_last_hole` | belt(cinch=0.6) |
| 64 | `belly_hollowed_to_spine` | cave_in(at=belly, depth=0.12) |
| 64 | `spine_visible_from_front` | exposed_spine(at=belly) |
| 64 | `folded_skin_flaps_at_waist` | skin_fold(at=waist, count=4) |
| 64 | `wooden_spoon_tucked_in_hair` | ladle(kind=spoon, at=scalp) |
| 64 | `bare_cracked_feet` | crackle(at=feet, kind=dry) |
| 65 | `chunks_bitten_from_own_arm` | bite_marks(at=l_arm, count=4, deep=1) |
| 65 | `stewpot_carried_on_hip` | vessel(kind=pot, at=l_hip) |
| 65 | `blood_stiff_apron` | apron() + stain(kind=blood, at=apron, colour=fluid) |
| 65 | `meat_cleaver_in_belt` | belt() + blade(kind=cleaver, at=belt) |
| 65 | `tall_toque_stained` | headwear(kind=toque_hat) + stain(kind=grease, at=hat) |
| 66 | `shirt_stuffed_with_mouldy_bread` | bulge_stuffing(at=chest, kind=bread) |
| 66 | `blue_mould_spreading_onto_skin` | mould(at=chest, colour=#3a6a9a) |
| 66 | `spore_puffs_from_mouth` | smoke(at=mouth, kind=spores, colour=#c0d0c0) |
| 66 | `crust_crammed_in_cheeks` | swell(at=cheeks, factor=1.4) + packed_fill(at=mouth, kind=bread) |
| 66 | `fingers_furred_white` | mould(at=fingers, kind=fur, colour=#f0f0ea) |
| 67 | `forearm_opened_lengthwise` | gash(at=l_forearm, length=0.18, open=1) |
| 67 | `own_tendons_strung_as_fiddle_strings` | tendons(at=l_forearm, count=4, taut=1) |
| 67 | `bow_of_rib_bone` | bow(kind=rib, at=r_hand) |
| 67 | `patched_tailcoat` | coat(kind=tailcoat) + patches(count=5) |
| 67 | `fingers_bloody_from_playing` | stain(kind=blood, at=fingers, colour=fluid) |
| 68 | `gums_receded_teeth_long` | exposed_teeth(at=mouth, length=1.6) |
| 68 | `bleeding_gums_dripping` | drip_system(from=mouth, fluid=fluid) |
| 68 | `old_wounds_reopened` | gash(at=body, count=4) + weeping_wound(at=gashes, fluid=fluid) |
| 68 | `dark_spots_under_skin` | flush(kind=bruise, at=body, count=20, colour=#3a1a2a) |
| 68 | `loose_teeth_wobbling` | exposed_teeth(at=mouth, tilt=random) |
| 69 | `body_stretched_eight_feet_tall` | stretch(at=body, length=1.5) |
| 69 | `knobbed_swollen_joints` | swell(at=joints, factor=1.6) |
| 69 | `arms_reaching_below_knees` | stretch(at=arms, length=0.4) |
| 69 | `skin_split_over_elbows` | skin_split(at=elbows, count=1) |
| 69 | `stovepipe_hat` | headwear(kind=stovepipe_hat) |
| 70 | `translucent_belly_showing_empty_gut` | translucent_skin(at=belly) + gut_coils(at=belly, empty=1) |
| 70 | `licking_floor_tongue_out` | tongue_out(length=0.1, to=floor) |
| 70 | `crawling_on_all_fours` | pose(body=all_fours) |
| 70 | `knees_worn_through` | raw_patch(at=knees) + bone_segment(at=knees) |
| 70 | `hair_falling_out_in_clumps` | hair_patch(kind=clumps, bald=0.6) |
| 71 | `chest_skin_flayed_and_pinned_back` | flay(at=chest, pinned=1) |
| 71 | `organs_tagged_with_paper_labels` | organ_set(at=chest) + sign(kind=tag, at=organs, count=5) |
| 71 | `brass_pins_through_skin_flaps` | pins(kind=brass, at=chest_flaps, count=8) |
| 71 | `number_seven_inked_on_forehead` | mark(at=forehead, text=7, colour=#101030) |
| 71 | `toe_tag_on_ankle` | sign(kind=tag, at=ankle, count=1) |
| 72 | `head_inside_glass_jar` | jar(kind=specimen, at=head) |
| 72 | `yellow_preserving_fluid_in_jar` | packed_fill(kind=fluid, target=jar, colour=fluid) |
| 72 | `neck_stump_corked_into_jar_base` | stump(at=neck) + jar(kind=cork, at=jar_base) |
| 72 | `hair_floating_in_jar` | hair_long(kind=floating, length=0.15) |
| 72 | `formaldehyde_drip_down_collar` | drip_system(from=jar_base, fluid=fluid) |
| 73 | `entirely_skinless_red_muscle` | flay(at=body) + skin_texture(kind=muscle, colour=#9a1a1a) |
| 73 | `own_skin_draped_over_arm_like_coat` | skin_drape(at=l_arm) |
| 73 | `lidless_eyes` | eye_variant(kind=lidless) |
| 73 | `tendons_visible_on_hands` | tendons(at=hands, count=5) |
| 73 | `muscle_fibres_glistening` | sheen(kind=wet, at=body) |
| 74 | `five_trepanned_holes_in_skull` | wound_hole(at=scalp, count=5, radius=0.015, clean=1) |
| 74 | `brain_bulging_through_holes` | organ_out(kind=brain, at=scalp_holes) |
| 74 | `cracked_pince_nez` | spectacles(kind=pince_nez, crack=1) |
| 74 | `bone_drill_in_hand` | tool(kind=drill, at=r_hand) |
| 74 | `dried_blood_down_temples` | stain(kind=blood_streak, at=temples, colour=fluid) |
| 75 | `cadaver_hook_in_own_back` | hook(at=back, size=0.15) |
| 75 | `sack_over_shoulder_with_foot_out` | sack(at=l_shoulder) + extra_limb(kind=foot, at=sack) |
| 75 | `shovel_in_hand` | spade(at=r_hand) |
| 75 | `coat_pockets_full_of_teeth` | coat(kind=greatcoat) + embedded_bits(kind=teeth, at=pockets, count=20) |
| 75 | `dirt_under_every_nail` | nails(kind=dirty) |
| 76 | `electrodes_screwed_into_temples` | electrode(at=temples, count=2) |
| 76 | `burn_marks_at_contact_points` | burn(at=temples, kind=scorch) |
| 76 | `copper_wires_trailing` | rope(kind=wire, from=temples, length=0.8, material=copper) |
| 76 | `jaw_twitching_open_shut` | mouth_variant(kind=agape) |
| 76 | `singed_eyebrows` | burn(at=brow, kind=singe) |
| 77 | `removable_belly_plate_hanging_open` | hatch(at=belly, kind=hinged_plate, open=70) |
| 77 | `nest_of_organs_in_belly` | organ_set(at=belly, kind=nest) |
| 77 | `pearl_necklace` | necklace(kind=pearl) |
| 77 | `glass_eyelashes` | eye_variant(kind=glass_lashes, material=glass) |
| 77 | `real_hair_glued_on` | hair_patch(kind=glued, gaps=1) |
| 78 | `spine_exposed_entire_length` | exposed_spine(at=back, length=full) |
| 78 | `walks_bent_backward_in_bridge` | pose(body=bridge) |
| 78 | `head_upside_down_between_feet` | head_tilt(angle=180, at=feet) |
| 78 | `skin_split_down_back` | skin_split(at=back, count=1, length=0.5) |
| 78 | `ribs_flared_open` | exposed_ribcage(open=1, flare=40) |
| 79 | `torso_sitting_in_surgeons_bucket` | vessel(kind=bucket, at=hips) + amputate(at=hips) |
| 79 | `bucket_full_of_amputated_limbs` | carried_body(kind=limbs, at=bucket, count=8) |
| 79 | `stolen_limbs_used_as_legs` | extra_limb(kind=leg, count=3, at=bucket, mismatched=1) |
| 79 | `sawdust_clotted_with_blood` | crust(kind=sawdust, at=bucket, colour=fluid) |
| 79 | `bone_saw_in_one_hand` | blade(kind=bone_saw, at=r_hand) |
| 80 | `iron_mortsafe_cage_round_body` | cage(at=body, bars=10, material=iron) |
| 80 | `cage_bars_fused_into_flesh` | fuse(at=body, with=cage) |
| 80 | `hair_growing_through_bars` | hair_long(kind=strands, length=0.5, through=cage) |
| 80 | `padlock_on_chest` | padlock(at=chest) |
| 80 | `rust_stains_on_skin` | stain(kind=rust, at=body, colour=#7a3a1a) |
| 81 | `black_frostbitten_nose` | necrosis(at=nose) |
| 81 | `black_fingers_dropping_off` | necrosis(at=fingers, drop=2) |
| 81 | `icicles_hanging_from_beard` | beard(kind=full) + icicles(at=beard, count=12) |
| 81 | `frost_crusted_eyelashes` | frost(at=eyes) |
| 81 | `rope_coiled_at_waist` | rope(kind=coil, at=waist) |
| 82 | `legs_broken_backward_at_knees` | limb_break(at=knees, angle=-60) |
| 82 | `spine_folded_sideways` | twist(at=spine, kind=fold_side, angle=40) |
| 82 | `hair_frozen_into_spikes` | hair_long(kind=spikes, count=24, frozen=1) |
| 82 | `ice_axe_through_thigh` | impaled(kind=ice_axe, at=l_thigh) |
| 82 | `blood_frozen_in_red_icicles` | icicles(at=l_thigh, count=6, colour=fluid) |
| 83 | `eyes_frozen_to_ice_crystals` | eye_variant(kind=ice_crystal) |
| 83 | `frozen_tear_tracks` | icicles(at=cheeks, kind=track) |
| 83 | `cheeks_split_by_frost` | skin_split(at=cheeks, count=2) |
| 83 | `fur_hat_frozen_stiff` | headwear(kind=fur_hat) + frost(at=hat) |
| 83 | `traps_hung_on_bandolier` | harness(kind=bandolier) + trap(kind=jaw, count=3) |
| 84 | `sledge_harness_cut_into_chest` | harness(at=chest, kind=sledge) + groove(at=chest, kind=strap) |
| 84 | `frozen_companions_head_on_sledge` | cart(kind=sledge) + carried_body(kind=head, at=sledge, frost=1) |
| 84 | `snow_goggles_cracked` | spectacles(kind=snow_goggles, crack=1) |
| 84 | `lips_cracked_and_bleeding` | crackle(at=lips, kind=dry) + drip_system(from=lips, fluid=fluid) |
| 84 | `toes_through_split_boots` | boots(kind=split, toes=1) |
| 85 | `ice_shards_through_body` | impaled(kind=ice_shard, count=5, at=body) |
| 85 | `hair_frozen_in_swirl` | hair_long(kind=swirl, frozen=1) |
| 85 | `skin_frost_burned_white` | frost(at=body, colour=#e8f0f4) |
| 85 | `perfectly_preserved_braids` | hair_long(kind=braid, length=waist) |
| 85 | `blue_lips` | flush(at=lips, colour=#3a5aa0) |
| 86 | `ice_ring_frozen_round_waist` | ice_slab(at=waist, kind=ring) |
| 86 | `lower_body_waterlogged_and_bloated` | bloat(at=legs, factor=1.6) |
| 86 | `frozen_skates_on_feet` | boots(kind=skates) |
| 86 | `lips_and_fingers_blue` | flush(at=lips, colour=#3a5aa0) + flush(at=fingers, colour=#3a5aa0) |
| 86 | `pond_weed_on_legs` | overgrowth(kind=weed, at=legs, density=medium) |
| 87 | `axe_frozen_to_hand` | blade(kind=axe, at=r_hand) + frost(at=r_hand) |
| 87 | `beard_frozen_solid_to_belt` | beard(kind=full, length=0.4) + frost(at=beard) + belt() |
| 87 | `frost_fur_on_shoulders` | frost(at=shoulders, kind=hoar) |
| 87 | `arrow_wounds_frosted_over` | arrows(count=3, at=chest) + frost(at=arrows) |
| 87 | `horned_helm_iced` | headwear(kind=horned_helmet) + icicles(at=helmet, count=8) |
| 88 | `one_side_crushed_flat` | squash(at=side_r, factor=0.3) |
| 88 | `packed_snow_in_crushed_side` | packed_fill(at=side_r, kind=snow) |
| 88 | `arm_bent_like_folded_paper` | limb_break(at=r_arm, count=3, kind=fold) |
| 88 | `eye_popped_from_crushed_side` | eye_variant(kind=popped, side=r) |
| 88 | `milkmaids_yoke_snapped` | yoke(snapped=1) |
| 89 | `swollen_purple_toes_bursting_boots` | swell(at=toes, factor=1.6) + flush(at=toes, colour=#5a2a6a) + boots(kind=split, toes=1) |
| 89 | `scabbed_chilblains_on_knuckles` | crust(kind=scab, at=knuckles) |
| 89 | `newspaper_stuffed_in_coat` | coat(kind=ragged) + bulge_stuffing(at=coat, kind=newspaper) |
| 89 | `nose_dripping_icicle` | icicles(at=nose, count=1) |
| 89 | `matchbox_tray_round_neck` | yoke(at=neck, kind=matchbox_tray) |
| 90 | `mammoth_tusk_through_torso` | impaled(kind=tusk, at=chest) |
| 90 | `fur_parka_matted_with_blood` | coat(kind=parka) + stain(kind=blood, at=parka, colour=fluid) |
| 90 | `bone_spear_in_hand` | staff(kind=spear, at=r_hand, material=bone) |
| 90 | `ochre_handprints_on_face` | mark(at=face, kind=handprint, colour=#b0601a) |
| 90 | `necklace_of_teeth` | necklace(kind=teeth) |
| 91 | `body_is_a_grave_mound` | mound_shape(height=1.2, spread=1.4) |
| 91 | `headstone_fused_into_back` | headstone(at=back) + fuse(at=back, with=headstone) |
| 91 | `coffin_ends_lodged_in_belly` | coffin(kind=end, count=2, at=belly) |
| 91 | `hands_are_iron_spades` | spade(at=hands, replace=1) |
| 91 | `worms_pouring_from_soil_skin` | vermin(kind=worms, at=body, count=40) |
| 91 | `wreath_of_dead_lilies_on_head` | headwear(kind=lily_wreath, at=head) |
| 92 | `all_bone_body_flesh_worn_as_cape` | skin_drape(at=shoulders, kind=cape) |
| 92 | `top_hat_on_bare_skull` | skull_head() + headwear(kind=top_hat) |
| 92 | `monocle_in_empty_socket` | empty_socket(side=r) + spectacles(kind=monocle) |
| 92 | `ruff_of_extra_ribs` | ruff(kind=ribs) |
| 92 | `walking_cane_of_femur` | staff(kind=femur) |
| 92 | `gold_teeth_in_skull` | exposed_teeth(at=mouth, material=gold, count=4) |
| 93 | `jaw_unhinged_to_chest` | mouth_variant(kind=unhinged, drop=0.25) |
| 93 | `blood_tears_streaming` | drip_system(from=eyes, kind=tear, fluid=fluid) |
| 93 | `grey_hair_streaming_upward` | hair_long(kind=upward, length=0.6) |
| 93 | `shroud_in_tatters_floating` | shroud(torn=1, float=1) |
| 93 | `throat_split_from_screaming` | gash(at=throat, length=0.08, open=1) |
| 93 | `no_legs_below_knees` | amputate(at=knees) + pose(hover=0.3) |
| 94 | `moose_skull_head_on_human_body` | animal_part(kind=moose_skull, at=head) |
| 94 | `antlers_wrapped_in_bandage` | animal_part(kind=antlers) + bandage(at=antlers) |
| 94 | `bandages_rotting_with_brown_seepage` | bandage(at=body) + stain(kind=seep, at=bandage, colour=fluid) |
| 94 | `canopic_jars_hanging_from_belt` | belt() + jar(kind=canopic, count=4, at=belt) |
| 94 | `dried_flesh_showing_through_gaps` | cloth_rot_hole(target=bandage, count=6) + skin_texture(kind=leather) |
| 94 | `scarab_beetles_crawling` | vermin(kind=scarab_beetle, count=12) |
| 95 | `body_of_congealed_gravy` | coat_fluid(kind=gravy, opacity=0.85) + melt(at=body) |
| 95 | `gravy_skin_wrinkling_on_surface` | skin_texture(kind=gravy_skin) |
| 95 | `meal_bones_floating_inside` | embedded_bits(kind=bones, count=12) |
| 95 | `giant_ladle_in_hand` | ladle(at=r_hand, size=0.8) |
| 95 | `hairnet_over_gravy_head` | headwear(kind=hairnet) |
| 95 | `gravy_dripping_in_thick_ropes` | drip_system(from=body, kind=rope, fluid=fluid) |
| 96 | `organ_pipes_of_bone_grown_from_back` | organ_pipes(count=9, material=bone) |
| 96 | `crank_through_his_ribs` | crank(at=ribs) |
| 96 | `monkey_skeleton_on_shoulder` | animal_part(kind=monkey_skeleton, at=l_shoulder) |
| 96 | `bellows_lung_pumping_in_chest` | bellows(at=chest) |
| 96 | `fingers_worn_to_bone_from_cranking` | finger_bones(at=r_hand, count=4) |
| 97 | `moth_eaten_holes_through_skin` | wound_hole(at=body, count=20, radius=0.02) |
| 97 | `moths_pouring_from_face_holes` | swarm(kind=moth, at=face, count=30) |
| 97 | `cocoons_hanging_from_arms` | cocoon(at=arms, count=8) |
| 97 | `wings_of_rotten_lace` | wings(kind=lace, rot=1) |
| 97 | `dusty_powder_shedding` | falling_bits(kind=powder, colour=#d8d0b8) |
| 98 | `towering_mitre_crawling_with_flies` | headwear(kind=mitre_hat, height=0.5) + swarm(kind=fly, at=hat, count=40) |
| 98 | `papal_robes_soaked_with_pus` | robe(kind=papal) + stain(kind=pus, at=robe, colour=fluid) |
| 98 | `rotted_hand_raised_in_blessing` | pose(arms=blessing) + necrosis(kind=rot, at=r_hand) |
| 98 | `ring_sunk_into_swollen_finger` | swell(at=r_fingers, factor=1.5) + ring(at=finger, sunk=1) |
| 98 | `censer_swinging_green_smoke` | lantern(kind=censer, at=l_hand) + smoke(at=censer, colour=#5a9a3a) |
| 99 | `dead_oak_trunk_body` | bark_trunk(height=2.0, girth=0.5) |
| 99 | `three_hanged_corpses_on_branches` | carried_body(kind=hanged, count=3) |
| 99 | `nooses_on_every_branch` | noose(at=branches, count=8) |
| 99 | `roots_as_walking_legs` | roots(at=base, count=4, walk=1) |
| 99 | `crows_perched_on_crown` | crow(count=5, at=crown) |
| 100 | `giant_body_pierced_by_tiny_swords` | impaled(kind=tiny_sword, count=30, at=body) |
| 100 | `hundreds_of_tiny_arrows_in_back` | arrows(count=200, at=back, scale=0.2) |
| 100 | `index_finger_missing_stump` | missing_part(at=r_index) + stump(at=r_index) |
| 100 | `crown_dented_and_askew` | headwear(kind=crown, dent=1, tilt=15) |
| 100 | `tiny_ladders_left_on_legs` | ladder(count=3, scale=0.2, at=legs) |
