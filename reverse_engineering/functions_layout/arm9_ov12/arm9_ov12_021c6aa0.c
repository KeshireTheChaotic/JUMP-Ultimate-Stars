
/* JUS-CLASS ALTextImp::vfunc_27 [class-virtual] slot 27 of vtable 021d46e8 (own slot, not
   inherited) */

void ALTextImp::vfunc_27(int *param_1,int param_2,int param_3,undefined4 param_4)

{
  int iVar1;
  undefined4 uStack_18;
  
  uStack_18 = param_4;
  for (; (iVar1 = FUN_021c6ae8(param_2,0), iVar1 != 0 && (param_3 != 0)); param_3 = param_3 + -1) {
    iVar1 = FUN_021c6ae8(param_2,0);
    if (iVar1 == 10) {
      uStack_18 = 0x1000;
      (**(code **)(*param_1 + 0x74))(param_1,&uStack_18);
    }
    else {
      (**(code **)(*param_1 + 100))();
    }
    param_2 = param_2 + 2;
  }
  return;
}

