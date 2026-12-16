
/* JUS-CLASS ALCollision_02094f78_Derived_02097558::vfunc_24 [class-virtual] slot 24 of vtable
   02097558 (own slot, not inherited) */

undefined4 ALCollision_02094f78_Derived_02097558::vfunc_24(int param_1)

{
  int iVar1;
  
  if (*(int **)(param_1 + 0x18) == (int *)0x0) {
    return 0;
  }
  iVar1 = (**(code **)(**(int **)(param_1 + 0x18) + 0x30))();
  return *(undefined4 *)(iVar1 + 4);
}

