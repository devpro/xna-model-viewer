# writes the colors that the nodes of Blender compute in the vertices, because glTF only holds plain colors and images
import bpy


def get_shader(material):
    return next((node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED"), None) if material and material.node_tree else None


def is_computed(material):
    shader = get_shader(material)
    color = shader and shader.inputs["Base Color"]
    return bool(color and color.is_linked and color.links[0].from_node.type != "TEX_IMAGE")


def select(items):
    for item in bpy.context.view_layer.objects:
        item.select_set(item in items)

    bpy.context.view_layer.objects.active = items[0]


scene = bpy.context.scene
materials = [material for material in bpy.data.materials if is_computed(material)]
painted = {item for item in bpy.context.view_layer.objects if item.type == "MESH" and not item.hide_render and any(slot.material in materials for slot in item.material_slots)}
for item in painted:
    item.hide_set(False)

select(list(painted))
bpy.ops.object.make_single_user(object=True, obdata=True)
# applies the modifiers first, because the colors go in the vertices that they make
bpy.ops.object.convert(target="MESH")
painted = [item for item in bpy.context.selected_objects if len(item.data.polygons) > 0]

links = []
for material in {slot.material for item in painted for slot in item.material_slots if slot.material and slot.material.node_tree}:
    tree = material.node_tree
    output = next((node for node in tree.nodes if node.type == "OUTPUT_MATERIAL" and node.is_active_output), None)
    if output is None or not output.inputs["Surface"].is_linked:
        continue

    # shows the color alone, without any light, and stays white where glTF already holds the color
    glow = tree.nodes.new("ShaderNodeEmission")
    glow.inputs["Color"].default_value = (1, 1, 1, 1)
    if material in materials:
        color = get_shader(material).inputs["Base Color"]
        tree.links.new(color.links[0].from_socket, glow.inputs["Color"])
        tree.links.remove(color.links[0])
        color.default_value = (1, 1, 1, 1)

    links.append((tree.links, output.inputs["Surface"].links[0].from_socket, output.inputs["Surface"]))
    tree.links.new(glow.outputs["Emission"], output.inputs["Surface"])

# bakes in an empty scene, because Blender prepares all the objects again for each one
booth = bpy.data.scenes.new("Booth")
bpy.context.window.scene = booth
booth.render.engine = "CYCLES"
booth.cycles.samples = 1
booth.render.bake.target = "VERTEX_COLORS"
for item in painted:
    colors = item.data.color_attributes
    while len(colors) > 0:
        colors.remove(colors[0])

    colors.active_color = colors.new("Baked", "BYTE_COLOR", "CORNER")
    booth.collection.objects.link(item)
    select([item])
    bpy.ops.object.bake(type="EMIT")
    booth.collection.objects.unlink(item)

bpy.context.window.scene = scene
bpy.data.scenes.remove(booth)

for tree_links, source, target in links:
    tree_links.new(source, target)
