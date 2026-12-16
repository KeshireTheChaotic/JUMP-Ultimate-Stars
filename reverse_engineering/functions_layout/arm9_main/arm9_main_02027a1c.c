
/* JUS-CLASS ALObjectImp_020990e0::vfunc_26 [class-virtual] slot 26 of vtable 020990e0 (own slot,
   not inherited) */

void ALObjectImp_020990e0::vfunc_26(int param_1)

{
  undefined4 uVar1;
  
  if ((*(uint *)(*(int *)(param_1 + 0x30) + 8) & 7) >> 2 == 0) {
    return;
  }
  uVar1 = FUN_0201b45c();
  (**(code **)(**(int **)(param_1 + 0x30) + 0x24))(*(int **)(param_1 + 0x30),uVar1);
  return;
}

