
/* JUS-CLASS jus_Class_02094c34::vfunc_14 [class-virtual] slot 14 of vtable 02094c34 (own slot, not
   inherited) */

void jus_Class_02094c34::vfunc_14(int param_1,uint param_2)

{
  *(uint *)(param_1 + 8) = *(uint *)(param_1 + 8) & 0xffdfffff | (param_2 & 1) << 0x15;
  return;
}

