extends SceneTree
func _init():
	for p in ["res://assets/characters/anims.glb", "res://assets/characters/hunters/" + DirAccess.get_files_at("res://assets/characters/hunters")[0], "res://assets/animals/moose.glb", "res://assets/weapons/mosin.glb"]:
		if p.ends_with(".import") or p.ends_with(".json"): continue
		var s = load(p).instantiate()
		print("== ", p)
		_dump(s, 0)
	quit()
func _dump(n, d):
	if d > 4: return
	var extra = ""
	if n is AnimationPlayer: extra = str(n.get_animation_list().size()) + " anims " + str(n.get_animation_list().slice(0,4))
	if n is Skeleton3D: extra = str(n.get_bone_count()) + " bones"
	if n is MeshInstance3D: extra = str(n.mesh.get_surface_count()) + " surf"
	print("  ".repeat(d), n.name, " <", n.get_class(), "> ", extra)
	var i = 0
	for c in n.get_children():
		i += 1
		if i > 12: break
		_dump(c, d + 1)
