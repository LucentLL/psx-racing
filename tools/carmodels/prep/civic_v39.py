# EG_Independent_Textured_v39/Inspection/Civic_B18_closed.glb made ready for glb2parts.py (CM_PREP; it runs right after the import).
# The delivery has the B18 and its bay pieces fitted on the ENGINE's sheet: the game stands its own engine (CarEngineBay, at
# Engine_Mount) and its own bay kit there, so those objects go and their places stay as empties.
#   Eng_*, RG_*, Bay_*   left out
#   EG_aprons, WheelWell_Tower_FL / _FR, Floor_FrontPocket   one object, `Bay` (the name the game's tools know; a name that starts
#                        with "Wheel" would be read as a wheel)
#   Tailgate             stays shut: the game's parts know one rear lid, the upper glass (Hatch). Its objects sit on Body.
#   Engine_Mount         layout, clear box and downpipe as glb2parts wants them, measured in the delivery (Blender frame: x right,
#                        y ahead, z up; the mount's own +Y runs to the pulley end = the car's left, its +X ahead)
import bpy, math
from mathutils import Vector
sc = bpy.context.scene
def drop(o):
    for c in list(o.children):   # nothing of the car hangs under these
        raise Exception("prep: %s carries %s" % (o.name, c.name))
    bpy.data.objects.remove(o, do_unlink=True)
bays = {o.name: o for o in sc.objects if o.name.startswith("Bay_")}
want = {"Bay_Radiator", "Bay_Fan", "Bay_Battery", "Bay_Overflow"}
assert want <= set(bays), "prep: bay pieces missing: %s" % (want - set(bays))
for o in [o for o in sc.objects if o.name.startswith(("Eng_", "RG_", "Bay_"))]: drop(o)
# ---- the bay's sheet metal, one object
parts = [sc.objects[n] for n in ("EG_aprons", "WheelWell_Tower_FL", "WheelWell_Tower_FR", "Floor_FrontPocket")]
bpy.ops.object.select_all(action='DESELECT')
for p in parts: p.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
parts[0].name = "Bay"
# ---- the mount
em = sc.objects["Engine_Mount"]
assert (em.matrix_world.translation - Vector((0.11, 1.47, 0.39))).length < 1e-3, "prep: the mount moved: %s" % em.matrix_world.translation
em["layout"] = "transverse"
# front (pulley end: the car's left wall behind the tower), back (the car's right wall), left (the firewall), right (the fan), up (the hood), down
em["clear_box_m"] = [0.545, 0.49, 0.385, 0.30, 0.385, 0.22]
em["downpipe_m"] = [0.0, 1.70, 0.22]   # the merge of the four branches, ahead of the sump
em["downpipe_side"] = "+X"
# No Kit_ empties: a front-drive engine brings its own bay pieces, seated from the mount (engines147-1228), and an empty of the
# same name would pull a piece out of its place (CarEngineBay.Place). The shared kit then stands at its default places.
bpy.context.view_layer.update()
