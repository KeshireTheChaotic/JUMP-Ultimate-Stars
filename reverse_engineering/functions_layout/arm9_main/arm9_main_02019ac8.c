
/* JUS-CLASS jus_Class_02094c34::vfunc_10 [class-virtual] slot 10 of vtable 02094c34 (own slot, not
   inherited) */

void jus_Class_02094c34::vfunc_10(int param_1,uint param_2)

{
  *(uint *)(param_1 + 8) = *(uint *)(param_1 + 8) & 0xffffbfff | (param_2 & 1) << 0xe;
  return;
}

