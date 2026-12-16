
/* JUS-CLASS ALObjectImp_020990e0::vfunc_05 [class-virtual] slot 5 of vtable 020990e0 (own slot, not
   inherited) */

void ALObjectImp_020990e0::vfunc_05(int param_1)

{
  int iVar1;
  undefined4 uVar2;
  
  iVar1 = FUN_0201a228(8);
  uVar2 = 0;
  if (iVar1 != 0) {
    uVar2 = jus_Class_020947e4::jus_Class_020947e4(iVar1,param_1);
  }
  *(undefined4 *)(param_1 + 0x18) = uVar2;
  return;
}

