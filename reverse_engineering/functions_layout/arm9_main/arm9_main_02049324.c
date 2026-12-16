
/* JUS-CLASS jus_Class_02094c34::vfunc_12 [class-virtual] slot 12 of vtable 02094c34 (own slot, not
   inherited) */

void jus_Class_02094c34::vfunc_12(int param_1,uint param_2)

{
  *(uint *)(param_1 + 8) = *(uint *)(param_1 + 8) & 0xfffffeff | (param_2 & 1) << 8;
  return;
}

