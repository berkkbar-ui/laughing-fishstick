"""The layout of the kit sheet, shared by the models (footballer.py), the artwork (textures.py) and godot/shaders/cloth.gdshader.

One unit of the sheet is SPAN metres of cloth. The front of the shirt fills the left half and the back the right half,
the collar runs along the top edge and the sleeves lie in the strip below. Heights are those of a player whose neck is
NECK metres above the ground, so that badges and numbers sit in the same place on every body.
"""
SPAN, NECK = 1.25, 1.55
FLOOR, BASE = .86, .36        # this height of the shirt lies on this line of the sheet
COLLAR = .965                 # the collar lies above this line
SHOULDER = .345               # the sleeves start here and run down
LONG = 1.75                   # a goalkeeper's long sleeve is drawn this much shorter
SHORTS, HEM = .50, .655       # the heights of the bottom line of the shorts' sheet and of the shorts' hem on it


def torso(x, z, back):
    """Sheet place of a point x metres to the player's right at height z."""
    return (.75 + x / SPAN if back else .25 - x / SPAN), BASE + (z - FLOOR) / SPAN


def sleeve(j, angle, along, long=False):
    """angle around the arm of side j, and the distance from the shoulder."""
    return .25 + .5 * j + angle * .062, SHOULDER - along / SPAN / (LONG if long else 1)


def leg(x, z, back):
    return (.75 + x / SPAN if back else .25 - x / SPAN), (z - SHORTS) / SPAN
