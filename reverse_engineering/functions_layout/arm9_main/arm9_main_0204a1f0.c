
/* JUS-CLASS jus_Class_02095d50::vfunc_21 [class-virtual] slot 21 of vtable 02095d50 (own slot, not
   inherited) */

undefined4 * jus_Class_02095d50::vfunc_21(undefined4 param_1,undefined4 param_2)

{
  undefined4 *puVar1;
  
  puVar1 = (undefined4 *)FUN_0201a228(0x50);
  if (puVar1 != (undefined4 *)0x0) {
    jus_Class_02095c74::jus_Class_02095c74(puVar1,param_1,param_2);
    *puVar1 = &vftable;
  }
  return puVar1;
}

