P=D:/WORK/VIDEOGAMES/SidneyHarbor/Toolchain/bpy-venv/Scripts/python.exe
S=D:/WORK/VIDEOGAMES/SidneyHarbor/SidneyHarbor/Tools/art_scripts/art/prev_buildings.py
O=D:/WORK/VIDEOGAMES/SidneyHarbor/SidneyHarbor/Reports/Sidney/art_preview/buildings
r() { $P $S -- $O/$1 "${@:2}" > /dev/null 2>&1; echo $1; }
r street_downtown.png street cozy_shop_3 cozy_shoprow_1 cozy_shop_9 cozy_apartment_0 cozy_shop_6 cozy_shoprow_3 cozy_shop_1
r street_residential.png street cozy_house_5 cozy_cottage_2 cozy_house_2 cozy_cottage_0 cozy_house_7 cozy_cottage_5
r street_downtown_night.png night cozy_shop_3 cozy_shoprow_1 cozy_shop_9 cozy_apartment_0 cozy_shop_6 cozy_shoprow_3 cozy_shop_1
r street_residential_night.png night cozy_house_5 cozy_cottage_2 cozy_house_2 cozy_cottage_0 cozy_house_7 cozy_cottage_5
r sheet_cottages_0-4.png sheet cozy_cottage_0 cozy_cottage_1 cozy_cottage_2 cozy_cottage_3 cozy_cottage_4
r sheet_cottages_5-9.png sheet cozy_cottage_5 cozy_cottage_6 cozy_cottage_7 cozy_cottage_8 cozy_cottage_9
r sheet_houses_0-5.png sheet cozy_house_0 cozy_house_1 cozy_house_2 cozy_house_3 cozy_house_4 cozy_house_5
r sheet_houses_6-11.png sheet cozy_house_6 cozy_house_7 cozy_house_8 cozy_house_9 cozy_house_10 cozy_house_11
r sheet_shops_0-5.png sheet cozy_shop_0 cozy_shop_1 cozy_shop_2 cozy_shop_3 cozy_shop_4 cozy_shop_5
r sheet_shops_6-11.png sheet cozy_shop_6 cozy_shop_7 cozy_shop_8 cozy_shop_9 cozy_shop_10 cozy_shop_11
r sheet_shoprows.png sheet cozy_shoprow_0 cozy_shoprow_1 cozy_shoprow_2 cozy_shoprow_3 cozy_shoprow_4 cozy_shoprow_5
r sheet_apartments_0-1.png sheet cozy_apartment_0 cozy_apartment_1
r sheet_apartments_2-3.png sheet cozy_apartment_2 cozy_apartment_3
r sheet_far.png sheet cozy_far_0 cozy_far_1 cozy_far_2
r close_apartment_2.png close cozy_apartment_2
r close_cottage_1.png close cozy_cottage_1
echo ALLDONE
