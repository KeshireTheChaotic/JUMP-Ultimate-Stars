
/* JUS-CLASS ALObjectImp_020990e0::vfunc_38 [class-virtual] slot 38 of vtable 020990e0 (own slot,
   not inherited) */

void ALObjectImp_020990e0::vfunc_38(int param_1,int param_2)

{
  *(byte *)(param_1 + 0x29) = *(byte *)(param_1 + 0x29) & 0xfd | (param_2 == 0) << 1;
  FUN_02027edc();
  return;
}

