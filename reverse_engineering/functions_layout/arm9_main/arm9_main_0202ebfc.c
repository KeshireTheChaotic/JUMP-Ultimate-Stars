
/* JUS-CLASS ALCollision_02094f78_Derived_02097558::vfunc_60 [class-virtual] slot 60 of vtable
   02097558 (own slot, not inherited) */

undefined4 ALCollision_02094f78_Derived_02097558::vfunc_60(int *param_1,undefined4 param_2)

{
  int *piVar1;
  undefined4 uVar2;
  
  piVar1 = (int *)(**(code **)(*param_1 + 0x58))();
  if (piVar1 == (int *)0x0) {
    return DAT_02093bf0;
  }
  uVar2 = (**(code **)(*param_1 + 0x5c))(param_1,param_2);
  uVar2 = (**(code **)(*piVar1 + 0x50))(piVar1,uVar2);
  return uVar2;
}

