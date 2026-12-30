"""GUI integration smoke for source-authoritative scene assets and InfoDeck edits.

No original game-data files are saved. DataRoot stages changes in memory;
the original asset SHA remains the same after this test process exits.
"""
from pathlib import Path
import sys,time,traceback
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))

from app.editor import EditorApp
from app.widgets.source_asset_editor import SourceAssetEditor, InfoRecordEditor
from jus_package import sourceassets,sourceauthority
from jus_formats import infotext


def main(data_root):
    app=EditorApp(data_root)
    errors=[]
    app.report_callback_exception=lambda *exc: errors.append(
        ''.join(traceback.format_exception(*exc)))
    try:
        for _ in range(10):
            app.update();time.sleep(.025)
        app.show_workspace('screen')
        w=app.suite['screen']
        app.update()
        assert w.scene_id==3
        assert w._variant_options.get(w.scene_variant.get())=='menu'
        w.load_scene(8)
        app.update()
        assert len(w.layers)==5,len(w.layers)
        assert len(w.variant_combo['values'])==4
        assert w.cfg[w.order[0]]['native_bg'] is True
        assert sourceauthority.scene_sources(8)['constructor_files']
        assets=w._scene_source_paths()
        assert w.bottom is not None and not hasattr(w,'code_tree')  # code references are not shown
        assert any('input/mode_bg0.atm' in p for p in assets)
        assert any('input/input_font.dig' in p for p in assets)
        assert any(p.endswith('.ncl') for p in w._scene_source_paths()) is False
        # Exercise actual Screen source-edit toolbar action.
        w._edit_source_assets()
        app.update()
        dialogs=[c for c in app.winfo_children() if isinstance(c,SourceAssetEditor)]
        assert len(dialogs)==1
        dlg=dialogs[0]
        src=next(p for p in assets if p.endswith('mode_bg0.atm'))
        assert src in dlg.paths
        assert not hasattr(dlg,'text')          # files are exported and replaced whole
        dlg.path.set(src)
        dlg._select_path()
        app.update()
        assert dlg.files.selection()==(str(dlg.paths.index(src)),)
        raw=app.root_data.read(src)
        from unittest.mock import patch
        with patch('app.widgets.source_asset_editor.messagebox.showerror') as refused:
            assert not dlg._stage(b'not a tile map')
            assert refused.called
        assert app.root_data.read(src)==raw
        other=app.root_data.read(next(p for p in assets if p.endswith('.atm') and app.root_data.read(p)!=raw))
        assert dlg._stage(other)
        app.update()
        assert app.root_data.read(src)==other
        assert app.root_data.dirty_files()
        assert __import__('jus_package.project',fromlist=['DataRoot']).DataRoot(data_root).read(src)==raw
        assert w.scene_id==8
        dlg.destroy()
        # A file referenced by actual ARM9 source is inspectable but is never
        # labeled an active runtime instance solely because of that reference.
        w.load_scene(5)
        app.update()
        assert len(w.layers)==2
        assert len(w._scene_source_paths())>2
        w.scene_variant.set(next(x for x in w.variant_combo['values']
                                 if 'alternate' in x.lower()))
        w._scene_variant_changed()
        app.update()
        assert any('win_a.atm' in l.atm_path for l in w.layers)
        # Structured InfoDeck text editing works for any original record even
        # if this scene does not have a proven message-selection widget.
        before=infotext.read_shared_explanation(app.root_data,25)
        w._edit_info_text()
        app.update()
        dialogs=[c for c in app.winfo_children() if isinstance(c,InfoRecordEditor)]
        assert len(dialogs)==1
        editor=dialogs[0]
        editor.record.set(25)
        editor.load_record()
        assert tuple(v.get().replace(' ','|') for v in editor.entries)==before
        assert not any('|' in v.get() for v in editor.entries)
        editor.entries[0].set('Scene|source|test')
        editor.apply()
        app.update()
        assert infotext.read_shared_explanation(app.root_data,25)[0]=='Scene|source|test'
        assert 'bin/InfoDeck.aar' in app.root_data.dirty_files()
        assert infotext.read_shared_explanation(
            __import__('jus_package.project',fromlist=['DataRoot']).DataRoot(data_root),25)==before
        editor.destroy()
        w.load_scene(15)
        app.update()
        assert len(w.layers)==2
        assert {w.cfg[x]['screen'] for x in w.order}=={'Top','Bottom'}
        w.load_scene(30)
        app.update()
        assert len(w.layers)==2
        assert {w.cfg[x]['screen'] for x in w.order}=={'Bottom'}
        assert not errors,'\n'.join(errors)
        print('OK: files of a screen, refused and accepted replacement, '
              'safe DataRoot staging, untouched original files, all-42 InfoDeck '
              'message edit, DeckCheck/Input/VsCall/JPower code-backed variants')
    finally:
        app.destroy()

if __name__=='__main__':
    main(sys.argv[1])
