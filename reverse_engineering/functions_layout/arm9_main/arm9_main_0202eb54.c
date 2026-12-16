
/* JUS-CLASS ALCollision_02094f78_Derived_02097558::vfunc_58 [class-virtual] slot 58 of vtable
   02097558 (own slot, not inherited) */

void ALCollision_02094f78_Derived_02097558::vfunc_58
               (int *param_1,undefined4 param_2,undefined4 param_3,undefined4 param_4)

{
  int *piVar1;
  undefined4 uVar2;
  
  piVar1 = (int *)(**(code **)(*param_1 + 0x58))();
  if (piVar1 == (int *)0x0) {
    return;
  }
  uVar2 = (**(code **)(*param_1 + 0x5c))(param_1,param_2);
  (**(code **)(*piVar1 + 0x48))(piVar1,uVar2,param_3,*(code **)(*piVar1 + 0x48),param_4);
  return;
}

