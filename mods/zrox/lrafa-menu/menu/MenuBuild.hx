import haxe.macro.Context;
import haxe.macro.Expr;

/** Gives the movie's root (Haxe's boot clip) the fields Z-ROX calls, `zrox_set`, `zrox_hide`, `zrox_images` and `zrox_labels`. */
class MenuBuild {
	public static macro function rootFields():Array<Field> {
		var fields = Context.getBuildFields();
		for (name in ["zrox_set", "zrox_hide", "zrox_images", "zrox_labels"])
			fields.push({name: name, access: [APublic], kind: FVar(macro :Dynamic), pos: Context.currentPos()});
		return fields;
	}
}
