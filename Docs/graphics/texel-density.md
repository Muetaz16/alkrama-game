# كثافة الخامات (texel density)

قيست في `Corniche.unity` على كل سطح ضمن 300 م من موضع بدء اللاعب (السلاح والذراعان خارج القياس)، بالأداة `Assets/Editor/TexelDensity.cs`. 
المعيار: ≥ 512 بكسل/متر لما يقترب منه اللاعب (الجدران والأرض والسواتر)، و≥ 256 لما بعده. الوسيط موزون بمساحة المثلثات، والعُشير الأدنى (p10) يكشف الأجزاء الممطوطة.

- المساحة المقيسة: 754502 م² في 173 مادة (تُخطّت 0 شبكة غير مقروءة).
- عند 512 أو أكثر: 52% من المساحة. عند 256 أو أكثر: 65%.

| المادة | الخامة | المساحة م² | الوسيط px/m | p10 px/m | الحكم |
|---|---|---:|---:|---:|---|
| Sand | coast_sand_02_diff_2k (2048) | 152194 | 512 | 510 | يفي |
| Detail_KitTrim | concrete_floor_worn_001_diff_2k (2048) | 66779 | 858 | 493 | يفي |
| Asphalt | worn_asphalt_diff_2k (2048) | 63621 | 369 | 369 | يفي للبعيد فقط |
| Facade_image_2_v2 | image_2 (64) | 46555 | 16 | 16 | دون المعيار |
| Facade_image_3_v1 | image_3 (512) | 28719 | 135 | 135 | دون المعيار |
| Facade_image_1_v4 | image_1 (512) | 28319 | 143 | 143 | دون المعيار |
| Facade_image_9_v3 | image_9 (512) | 22991 | 143 | 143 | دون المعيار |
| Facade_image_4_v4 | image_4 (512) | 20963 | 143 | 143 | دون المعيار |
| Detail_KitPlaster1 | painted_plaster_wall_diff_2k (2048) | 19855 | 1019 | 979 | يفي |
| Detail_KitPlasterRuined | damaged_plaster_diff_2k (2048) | 16915 | 1037 | 858 | يفي |
| Detail_KitPlaster4 | damaged_plaster_diff_2k (2048) | 14725 | 1037 | 982 | يفي |
| Boulder | image_0 (1024) | 14630 | 116 | 76 | دون المعيار |
| Detail_KitBlock | broken_wall_diff_2k (2048) | 12491 | 1555 | 1287 | يفي |
| Detail_Sidewalk | concrete_floor_worn_001_diff_2k (2048) | 12362 | 1891 | 1891 | يفي |
| Facade_image_7_v3 | image_7 (2048) | 11772 | 135 | 135 | دون المعيار |
| Detail_KitPlaster0 | damaged_plaster_diff_2k (2048) | 11245 | 1024 | 858 | يفي |
| Detail_WallGrime | Grime (128) | 9904 | 30 | 20 | دون المعيار |
| Detail_SandSheet | SandSheet (256) | 9666 | 59 | 46 | دون المعيار |
| Detail_KitPlaster3 | painted_plaster_wall_diff_2k (2048) | 9071 | 1035 | 858 | يفي |
| Detail_KitPlaster2 | damaged_plaster_diff_2k (2048) | 8717 | 1024 | 858 | يفي |
| Detail_KitPlaster5 | painted_plaster_wall_diff_2k (2048) | 8382 | 1037 | 858 | يفي |
| Hero_urban_ruin_concrete | concrete_basecolor (1024) | 7762 | 341 | 341 | يفي للبعيد فقط |
| Detail_RainStreak | Streak (256) | 7319 | 75 | 60 | دون المعيار |
| Hero_urban_ruin_plaster | plaster_basecolor (1024) | 6357 | 341 | 341 | يفي للبعيد فقط |
| Seafront_WetSand | damp_beach_sand_diff_2k (2048) | 6217 | 450 | 449 | يفي للبعيد فقط |
| Facade_image_0_v2 | image_0 (2048) | 6126 | 135 | 135 | دون المعيار |
| Interior_StairConcrete | cracked_concrete_wall_diff_1k (1024) | 5330 | 512 | 512 | يفي |
| Facade_image_10_v3 | image_10 (2048) | 5113 | 143 | 143 | دون المعيار |
| Seafront_Sand | coast_sand_02_diff_2k (2048) | 4659 | 451 | 450 | يفي للبعيد فقط |
| Promenade | precast_stone_paving_diff_2k (2048) | 4451 | 1126 | 1126 | يفي |
| Facade_image_6 | image_6 (2048) | 4264 | 143 | 143 | دون المعيار |
| Detail_KitMetal | rusty_metal_02_diff_1k (1024) | 4151 | 512 | 429 | يفي |
| Interior_Wall1 | painted_plaster_wall_diff_2k (2048) | 4144 | 1024 | 1024 | يفي |
| car_suv_wrecked | car_suv_wrecked_base (2048) | 3892 | 84 | 42 | دون المعيار |
| Rubble | concrete_wall_008_diff_1k (1024) | 3836 | 287 | 187 | يفي للبعيد فقط |
| Detail_KitFrame | concrete_floor_worn_001_diff_2k (2048) | 3483 | 3072 | 2887 | يفي |
| Detail_KitShopShutter | Shutter (128) | 3348 | 64 | 54 | دون المعيار |
| Detail_KitStone | precast_stone_paving_diff_2k (2048) | 3278 | 1037 | 858 | يفي |
| Interior_Ceiling | plastered_wall_02_diff_1k (1024) | 3177 | 512 | 512 | يفي |
| Facade_image_8_v4 | image_8 (2048) | 3170 | 143 | 143 | دون المعيار |
| Interior_FloorTiles | worn_tile_floor_diff_1k (1024) | 3008 | 614 | 614 | يفي |
| Detail_SandDrift | Sand (256) | 2703 | 62 | 62 | دون المعيار |
| Detail_Soot | Soot (256) | 2698 | 64 | 59 | دون المعيار |
| Interior_Wall0 | painted_plaster_wall_diff_2k (2048) | 2599 | 1024 | 1024 | يفي |
| Detail_KitShutter1 | painted_plaster_wall_diff_2k (2048) | 2326 | 1943 | 1776 | يفي |
| Detail_RuinStone | rock_boulder_dry_diff_1k (1024) | 2274 | 771 | 631 | يفي |
| Facade_image_5_v3 | image_5 (2048) | 2205 | 67 | 67 | دون المعيار |
| Detail_Kerb | concrete_floor_worn_001_diff_2k (2048) | 2146 | 4017 | 4016 | يفي |
| Interior_Wall2 | damaged_plaster_diff_2k (2048) | 2113 | 1024 | 1024 | يفي |
| Detail_LighthouseBase_Stone | rock_boulder_dry_diff_1k (1024) | 2009 | 26 | 26 | دون المعيار |
| Detail_KitShutter2 | painted_plaster_wall_diff_2k (2048) | 1964 | 1942 | 1757 | يفي |
| Detail_RubbleHeap | rubble_diff_1k (1024) | 1963 | 831 | 674 | يفي |
| Facade_image_24_v4 | image_24 (512) | 1751 | 2 | 2 | دون المعيار |
| Detail_KitShutter3 | painted_plaster_wall_diff_2k (2048) | 1605 | 1934 | 1553 | يفي |
| Detail_KitShutter0 | painted_plaster_wall_diff_2k (2048) | 1553 | 1963 | 1777 | يفي |
| Detail_Pocks | Pocks (256) | 1462 | 98 | 83 | دون المعيار |
| Interior_WoodPainted | wood_peeling_paint_weathered_diff_1k (1024) | 1442 | 512 | 512 | يفي |
| Detail_Crack | Crack (512) | 1418 | 211 | 182 | دون المعيار |
| bus_wreck_rusty | bus_wreck_rusty_base (2048) | 1412 | 41 | 11 | دون المعيار |
| Detail_RoofRoom | damaged_plaster_diff_2k (2048) | 1388 | 773 | 732 | يفي |
