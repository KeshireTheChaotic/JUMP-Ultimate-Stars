
/* JUS-CLASS ALCollision_02094f78_Derived_02097558::vfunc_52 [class-virtual] slot 52 of vtable
   02097558 (own slot, not inherited) */

void ALCollision_02094f78_Derived_02097558::vfunc_52
               (undefined4 *param_1,int *param_2,undefined4 param_3,undefined4 param_4)

{
  int *piVar1;
  undefined4 uVar2;
  
  piVar1 = (int *)(**(code **)(*param_2 + 0x58))
                            (param_2,param_3,param_3,*(code **)(*param_2 + 0x58),param_4);
  if (piVar1 == (int *)0x0) {
    *param_1 = 0;
    return;
  }
  uVar2 = (**(code **)(*param_2 + 0x5c))(param_2,param_3);
  (**(code **)(*piVar1 + 0x30))(param_1,piVar1,uVar2);
  return;
}

