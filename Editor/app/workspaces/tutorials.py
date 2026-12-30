"""Editor for the steps of the seven tutorial scripts, in the bottom dock of the Level workspace.

The forms and their wording come from app.tutorial_copy.
Only six battle script slots and one separately launched deck script exist.
"""
from __future__ import annotations

import tkinter as tk
from tkinter import ttk,messagebox

from jus_formats import tutorial
from jus_package import tutorials as bindings
from .. import theme as T
from .. import tutorial_copy as copy
from app.problems import reason



class TutorialPanel:
    def __init__(self,workspace,parent):
        self.ws=workspace
        self.app=workspace.app
        self.scripts={}
        self.originals={}
        self.current=tutorial.TUTORIAL_FILES[0]
        self.node_id=None
        self.selected_index=None
        self._busy=False
        self.source_var=tk.StringVar(value=copy.script_name(self.current))
        self.step_var=tk.StringVar(value="Show text")
        self.form=[]                      # (copy.Field, tk variable, {button: variable} or Text widget)
        self.context_var=tk.StringVar(value="")
        self.frame=self._build(parent)

    def _build(self,parent):
        body=ttk.Frame(parent)
        body.pack(fill="both",expand=True)
        head=ttk.Frame(body)
        head.pack(fill="x",padx=8,pady=4)
        ttk.Label(head,text="Tutorial").pack(side="left")
        paths={copy.script_name(name):name for name in tutorial.TUTORIAL_FILES}
        source=ttk.Combobox(head,textvariable=self.source_var,values=list(paths),width=16,state="readonly")
        source.pack(side="left",padx=6)
        source.bind("<<ComboboxSelected>>",lambda _e:self.choose(paths[self.source_var.get()]))
        ttk.Label(head,textvariable=self.context_var,style="Muted.TLabel").pack(side="left",padx=8)

        middle=ttk.PanedWindow(body,orient="horizontal")
        middle.pack(fill="both",expand=True,padx=6,pady=3)
        lf=ttk.Frame(middle)
        middle.add(lf,weight=3)
        self.table=ttk.Treeview(lf,columns=("step","details"),
                                show="tree headings",selectmode="browse",height=8)
        k=self.ws.k
        self.table.heading("#0",text="No.")
        self.table.column("#0",width=int(56*k),stretch=False)
        for c,label,width in (("step","Step",150),("details","Details",430)):
            self.table.heading(c,text=label,anchor="w")
            self.table.column(c,width=int(width*k),stretch=c=="details",anchor="w")
        self.table.pack(side="left",fill="both",expand=True)
        scroll=ttk.Scrollbar(lf,orient="vertical",command=self.table.yview)
        scroll.pack(side="right",fill="y")
        self.table.configure(yscrollcommand=scroll.set)
        self.table.bind("<<TreeviewSelect>>",self.select_instruction)

        rf=ttk.Frame(middle)
        middle.add(rf,weight=2)
        actions=ttk.Frame(rf)
        actions.pack(side="bottom",fill="x",padx=6,pady=(4,2))
        self.change_button=ttk.Button(actions,text="Change step",command=self.update_command)
        self.change_button.pack(side="left")
        add=ttk.Button(actions,text="Insert before",command=self.insert_command)
        add.pack(side="left",padx=4)
        T.Tooltip(add,"Add these settings as a new step before the selected one.")
        self.delete_button=ttk.Button(actions,text="Delete step",command=self.delete_command)
        self.delete_button.pack(side="left")
        kind=ttk.Frame(rf)
        kind.pack(side="top",fill="x",padx=6,pady=(2,4))
        ttk.Label(kind,text="Step",width=10).pack(side="left")
        self.step_box=ttk.Combobox(kind,textvariable=self.step_var,values=list(copy.STEPS),state="readonly",width=26)
        self.step_box.pack(side="left")
        self.step_box.bind("<<ComboboxSelected>>",lambda _e:self.pick_step())
        self.form_frame=ttk.Frame(rf)
        self.form_frame.pack(side="top",fill="both",expand=True,padx=6)
        return body

    @property
    def deck(self):
        return self.current==bindings.DECK_FILE

    @staticmethod
    def _message(script,cmd):
        return script.message(cmd.arg1) if cmd.opcode==9 else ""

    def pick_step(self):
        """Empty form for another kind of step; the selected step's own form when it is that kind."""
        opcode=copy.STEPS[self.step_var.get()]
        s=self.scripts.get(self.current)
        cmd=s.commands[self.selected_index] if s and self.selected_index is not None else None
        if cmd is not None and cmd.opcode==opcode:
            self._show_form(opcode,cmd.arg1,cmd.arg2,self._message(s,cmd))
        else:
            self._show_form(opcode,1 if opcode==11 and not self.deck else 0,0,"")

    def _show_form(self,opcode,arg1,arg2,text):
        """Rows for the values of a step."""
        self._form_step=(opcode,arg1,arg2)
        for child in self.form_frame.winfo_children():
            child.destroy()
        self.form_frame.rowconfigure(0,weight=0)
        self.form=[]
        for row,entry in enumerate(copy.fields(opcode,arg1,arg2,self.deck,text)):
            ttk.Label(self.form_frame,text=entry.caption,width=10).grid(row=row,column=0,sticky="nw",pady=2)
            if entry.buttons:
                box=ttk.Frame(self.form_frame)
                box.grid(row=row,column=1,sticky="w")
                source={}
                for n,name in enumerate(copy.BUTTONS):
                    source[name]=tk.BooleanVar(value=name in entry.value)
                    ttk.Checkbutton(box,text=name,variable=source[name]).grid(row=n//4,column=n%4,sticky="w",padx=(0,8))
            elif entry.text:
                source=tk.Text(self.form_frame,height=5,width=36,undo=True,wrap="word",bg=T.PANEL2,fg=T.FG,
                               insertbackground=T.FG,relief="flat",font=T.UI_FONT)
                source.insert("1.0",entry.value)
                source.grid(row=row,column=1,sticky="nsew",pady=2)
                self.form_frame.rowconfigure(row,weight=1)       # a text is always the only row
            elif entry.choices:
                shown=next((k for k,v in entry.choices.items() if v==entry.value),str(entry.value))
                source=tk.StringVar(value=shown)
                box=ttk.Combobox(self.form_frame,textvariable=source,values=list(entry.choices),state="readonly",width=38)
                box.grid(row=row,column=1,sticky="w",pady=2)
                if entry.caption=="Action":
                    box.bind("<<ComboboxSelected>>",lambda _e,c=entry.choices,v=source:self._show_form(11,c[v.get()],0,""))
            else:
                source=tk.StringVar(value=str(entry.value))
                ttk.Spinbox(self.form_frame,textvariable=source,from_=-32768,to=65535,width=9).grid(
                    row=row,column=1,sticky="w",pady=2)
            self.form.append((entry,source))
        self.form_frame.columnconfigure(1,weight=1)

    def set_value(self,caption,value):
        """Fill one row of the form."""
        entry,source=next(x for x in self.form if x[0].caption==caption)
        if entry.buttons:
            for name,var in source.items():
                var.set(name in value)
        elif entry.text:
            source.delete("1.0","end")
            source.insert("1.0",value)
        else:
            source.set(value)

    def on_root(self):
        self.scripts={}
        self.originals={}
        root=self.app.root_data
        if root is not None:
            try:
                for name in tutorial.TUTORIAL_FILES:
                    data=root.read(name)
                    s=tutorial.Script.parse(data)
                    if s.build()!=data:
                        raise ValueError(f"{name} is not read completely")
                    self.scripts[name]=s
                    self.originals[name]=data
            except (OSError,ValueError,KeyError,UnicodeError) as exc:
                self.scripts.clear()
                self.originals.clear()
                self.app.status.set(f"The tutorials could not be read. {reason(exc)}")
        self.current=tutorial.TUTORIAL_FILES[0]
        self.choose(self.current)
        self.select_node(self.node_id)

    def select_node(self,node_id):
        self.node_id=node_id
        c=self.ws.missions.catalog
        if c is None or node_id is None or not 0<=node_id<c.graph.node_count:
            self._set_context()
            return
        name=bindings.binding_for_node(c,node_id)
        if name is not None and name in self.scripts:
            self.choose(name)
        self._set_context()

    def _set_context(self):
        """Which missions use the script. A battle with the tutorial rule plays one of six scripts
        (ov06 02171C20); ov05 02161184 loads the deck tutorial."""
        catalog=self.ws.missions.catalog
        if catalog is None:
            self.context_var.set("")
            return
        if self.deck:
            self.context_var.set("Deckmaking screen")
            return
        titles=[x.definition_name for x in bindings.consumer_summary(catalog,self.current)]
        titles=list(dict.fromkeys(titles))
        self.context_var.set("Used by "+", ".join(titles[:6])+(f" and {len(titles)-6} more" if len(titles)>6 else "")
                             if titles else "Not used by any mission")

    def choose(self,name):
        if name not in tutorial.TUTORIAL_FILES:
            return
        self.current=name
        self.source_var.set(copy.script_name(name))
        self.refresh()

    def refresh(self,select=0):
        self.table.delete(*self.table.get_children())
        self.selected_index=None
        s=self.scripts.get(self.current)
        if s is None:
            self._set_context()
            return
        for i,cmd in enumerate(s.commands):
            self.table.insert("","end",iid=str(i),text=str(i+1),
                values=(copy.step_name(cmd.opcode),
                        copy.summary(cmd.opcode,cmd.arg1,cmd.arg2,self.deck,self._message(s,cmd))))
        if s.commands:
            self.table.selection_set(str(min(max(0,select),len(s.commands)-1)))
            self.select_instruction()
        self._set_context()

    def select_instruction(self,_event=None):
        selected=self.table.selection()
        if not selected:
            return
        i=int(selected[0])
        s=self.scripts.get(self.current)
        if s is None or not 0<=i<len(s.commands):
            return
        cmd=s.commands[i]
        self.selected_index=i
        self.step_var.set(copy.step_name(cmd.opcode))
        last=cmd.opcode==copy.END
        self.step_box.configure(state="disabled" if last else "readonly")
        self.change_button.configure(state="disabled" if last else "normal")
        self.delete_button.configure(state="disabled" if last else "normal")
        self._show_form(cmd.opcode,cmd.arg1,cmd.arg2,self._message(s,cmd))

    def _change(self,script,label,select):
        self.ws.focus="tutorial"
        self.app.history.push("level-tutorial",label,self.snapshot())
        self.scripts[self.current]=script
        self.refresh(select)
        self.app._update_undo_label()
        self.app.update_dirty()
        self.app.status.set(f"{copy.script_name(self.current)} changed. Apply to keep it.")
        
    def _run(self,transform,label,select):
        try:
            if self.current not in self.scripts or self.selected_index is None:
                raise ValueError("Choose a step first.")
            script=transform()
        except UnicodeError:
            messagebox.showerror("Tutorial","The game's font does not have all of these characters.")
            return
        except (ValueError,IndexError,OverflowError) as exc:
            messagebox.showerror("Tutorial",reason(exc,"This step cannot be stored."))
            return
        if script.build()!=self.scripts[self.current].build():
            self._change(script,label,select)

    def _values(self):
        """The filled-in form: (opcode, arg1, arg2, text or None)."""
        opcode,arg1,arg2=self._form_step
        values,text=[],None
        for entry,source in self.form:
            if entry.buttons:
                values.append({name for name,var in source.items() if var.get()})
            elif entry.text:
                text=source.get("1.0","end-1c")
            elif entry.choices:
                values.append(entry.choices.get(source.get(),entry.value))
            else:
                try:
                    number=int(source.get())
                except ValueError:
                    raise ValueError(f"{entry.caption}: enter a whole number.") from None
                low,high=(0,65535) if entry.caption=="Frames" and opcode!=11 else (-32768,32767)
                if not low<=number<=high:
                    raise ValueError(f"{entry.caption}: enter a number from {low} to {high}.")
                values.append(number)
        if opcode==9 and not text:
            raise ValueError("Enter a text.")
        return (opcode,*copy.encode(opcode,values,self.deck,(arg1,arg2)),text)

    def _write(self,script,index,insert):
        opcode,arg1,arg2,text=self._values()
        old=script.commands[index]
        if not insert and opcode==9 and old.opcode==9 and text==script.message(old.arg1):
            return script
        step=tutorial.Instruction(opcode,arg1,arg2)
        script=script.insert(index,step) if insert else script.edit(index,step)
        return script.edit_message(index,text) if opcode==9 else script

    def update_command(self):
        i=self.selected_index
        self._run(lambda:self._write(self.scripts[self.current],i,False),"change tutorial step",i or 0)

    def insert_command(self):
        i=self.selected_index
        self._run(lambda:self._write(self.scripts[self.current],i,True),"insert tutorial step",i or 0)

    def delete_command(self):
        i=self.selected_index
        self._run(lambda:self.scripts[self.current].delete(i),
                  "delete tutorial step",max(0,(i or 0)-1))


    def snapshot(self):
        return {n:s.build() for n,s in self.scripts.items()}

    def restore(self,blobs):
        for path,blob in blobs.items():
            if path in tutorial.TUTORIAL_FILES:
                self.scripts[path]=tutorial.Script.parse(blob)
        self.refresh(self.selected_index or 0)
        self.app.update_dirty()

    @property
    def dirty(self):
        return any(s.build()!=self.originals.get(n) for n,s in self.scripts.items())

    def apply(self):
        if not self.dirty:
            return []
        changed=[]
        try:
            for name,s in self.scripts.items():
                blob=s.build()
                if blob!=self.originals[name]:
                    if tutorial.Script.parse(blob).build()!=blob:
                        raise ValueError(f"{name}: source command round-trip error")
                    changed.append((name,blob))
        except (ValueError,UnicodeError) as exc:
            messagebox.showerror("Tutorial",f"The tutorial could not be saved.\n{reason(exc, 'A step cannot be stored.')}")
            return None
        for name,blob in changed:
            self.app.root_data.write_file(name,blob)
            self.originals[name]=blob
        self.refresh(self.selected_index or 0)
        return [name for name,_ in changed]
