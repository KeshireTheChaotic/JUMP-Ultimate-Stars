"""Source-backed Level CAM and Archive ALOD/deck metadata display tests."""
from pathlib import Path
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from jus_formats import deckcompanion,stagecamera
from jus_package.project import DataRoot
from app.ui_copy import is_technical
from app.workspaces.level import LevelWorkspace
from app.inspectors.archive_member import render_archive_member_details

DATA=Path(r"D:\Library\Development\JUS\Data")


class Recorder:
    def __init__(self):self.rows=[]
    def clear(self):self.rows.clear()
    def section(self,*args,**kwargs):self.rows.append(("section",args,kwargs))
    def value(self,*args,**kwargs):self.rows.append(("value",args,kwargs))
    def evidence(self,*args,**kwargs):self.rows.append(("evidence",args,kwargs))
    def buttons(self,*args,**kwargs):self.rows.append(("buttons",args,kwargs))
    def entry(self,label,var,*args,**kwargs):self.rows.append(("entry",(label,var),kwargs))
    def combo(self,label,var,values,*args,**kwargs):self.rows.append(("combo",(label,var,values),kwargs))
    def text(self,*args,**kwargs):self.rows.append(("text",args,kwargs))

class Var:
    """tk.StringVar without a window."""
    def __init__(self,value=""):self.value=value
    def get(self):return self.value
    def set(self,value):self.value=value

def render(container,member,root=None):
    root=root or DataRoot(DATA)
    inspector=Recorder()
    editor=SimpleNamespace(
        root_data=root,container=container,member_details=inspector,_table=None,
        _selected_member=lambda:root.archive(container).get(member),
        add_member=lambda:None,rebuild_check=lambda:None,
        extract_member=lambda:None,replace_member=lambda:None,remove_member=lambda:None,
        after_archive_edit=lambda:None,status=Mock(),
        member_tree=SimpleNamespace(focus=lambda *a:"",exists=lambda row:False),
    )
    with patch("app.inspectors.archive_member.tk.StringVar",Var):
        render_archive_member_details(editor,lambda v,w=8:f"0x{v:0{w}X}")
    return inspector.rows


@unittest.skipUnless((DATA/"stage/stage.aar").is_file(),"Original stage data absent")
class OriginalFormatInspectorTests(unittest.TestCase):
    def camera_workspace(self,**more):
        path="stage/stage.aar|stage/bg_bb.cam"
        root=DataRoot(DATA)
        inspector=Recorder()
        space=SimpleNamespace(
            inspector=inspector,stage=SimpleNamespace(members={"cam":path},stem="bg_bb"),
            app=SimpleNamespace(root_data=root,history=Mock(),status=Mock(),
                                _update_undo_label=Mock(),update_dirty=Mock()),
            _camera_bytes=root.read(path),camera_dirty=False,sel_layer=None,_by_stage={},
            _stage_name=lambda stem:"Bobobo-bo Bo-bobo",_camera_speeds=LevelWorkspace._camera_speeds,
            _edit_camera=lambda:None,doc=lambda:"level-camera:bg_bb",refresh_inspector=Mock(),**more)
        return space,inspector

    def test_stage_selection_camera_is_shown_with_plain_names(self):
        space,inspector=self.camera_workspace()
        LevelWorkspace.refresh_inspector(space)
        cam=stagecamera.parse(space._camera_bytes)
        values=[args for kind,args,kw in inspector.rows if kind=="value"]
        for i,(x,y) in enumerate(cam.vertices):
            self.assertIn((f"Point {i+1}",f"{-x}, {-y}"),values)
        self.assertTrue(any(kind=="text" and "Battles do not use them" in args[0] for kind,args,kw in inspector.rows))
        self.assertFalse(any(is_technical(str(args)) for kind,args,kw in inspector.rows if kind not in ("evidence","buttons")))

    def test_changing_a_camera_point_keeps_every_other_value(self):
        space,_=self.camera_workspace()
        before=space._camera_bytes
        cam=stagecamera.parse(before)
        def answer(_master,_title,fields,_note):
            values=[field[1] for field in fields]
            values[5]+=8  # point 1, X
            return values
        with patch("app.workspaces.level.ask_numbers",side_effect=answer):
            LevelWorkspace._edit_camera(space)
        after=stagecamera.parse(space._camera_bytes)
        self.assertEqual(after.vertices[0],(cam.vertices[0][0]-8,cam.vertices[0][1]))
        self.assertEqual(after.vertices[1:],cam.vertices[1:])
        self.assertEqual((after.mode,after.header_pairs,after.reserved),(cam.mode,cam.header_pairs,cam.reserved))
        with patch("app.workspaces.level.ask_numbers",return_value=None):
            LevelWorkspace._edit_camera(space)
        space.app.history.push.assert_called_once_with("level-camera:bg_bb","change selection camera",before)

    def test_alod_archive_inspector_has_real_parents_not_raw_unknown(self):
        rows=render("chr/ChrArc.aar|chr/bb_b_01.aar","bb_b_01.aod")
        self.assertTrue(any(kind=="section" and "Part links" in args for kind,args,kw in rows))
        self.assertTrue(any(kind=="value" and args==("Effect 1","Follows sprite 1") for kind,args,kw in rows))
        self.assertTrue(any(kind=="evidence" and "1,247" in args[2] for kind,args,kw in rows))

    def test_rival_shows_and_changes_the_profile(self):
        path="deck/Deck.aar|deck/jard/p000.bin"
        root=DataRoot(DATA)
        old=deckcompanion.parse(root.read(path))
        rows=render("deck/Deck.aar","deck/jard/p000.bin",root)
        self.assertTrue(any(kind=="section" and "Rival" in args for kind,args,kw in rows))
        fields={args[0]:args for kind,args,kw in rows if kind in ("entry","combo")}
        self.assertEqual(set(fields),{"Name","Comment","Profile title","Place","Battles","Wins"})
        for caption in ("Profile title","Place"):
            self.assertIn(fields[caption][1].get(),fields[caption][2])
            self.assertNotIn("Not in the game data",fields[caption][1].get())
        self.assertFalse(any(is_technical(v[1].get()) for v in fields.values()))
        change=next(call for kind,args,kw in rows if kind=="buttons" for text,call in args if text=="Change rival")
        change()
        self.assertEqual(root.read(path),old.raw)      # nothing changed, nothing written
        self.assertEqual(root.dirty_files(),[])
        fields["Battles"][1].set("12");fields["Wins"][1].set("13")
        with patch("app.inspectors.archive_member.messagebox.showerror") as error:
            change()
        error.assert_called_once()
        fields["Wins"][1].set("7");fields["Place"][1].set(fields["Place"][2][3])
        change()
        new=deckcompanion.parse(root.read(path))
        self.assertEqual((new.battles,new.wins,new.location_index),(12,7,3))
        self.assertEqual((new.name,new.comment,new.profile_name_index,new.raw[0x36:0x38],new.raw[0x3C:]),
                         (old.name,old.comment,old.profile_name_index,old.raw[0x36:0x38],old.raw[0x3C:]))


if __name__=="__main__":unittest.main()
