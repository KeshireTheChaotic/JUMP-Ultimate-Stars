
/* JUS-CLASS ALWidgetBase_0209c1e0_Part_0209647c::ALWidgetBase_0209c1e0_Part_0209647c [class-owned]
   stores vtable 0209647c into *this (constructor) */

undefined4 *
ALWidgetBase_0209c1e0_Part_0209647c::ALWidgetBase_0209c1e0_Part_0209647c(undefined4 *param_1)

{
  *param_1 = &jus_Class_02094268::vftable;
  *(undefined2 *)(param_1 + 1) = 1;
  *param_1 = &vftable;
  param_1[2] = 0xffffffff;
  FUN_02024e9c(param_1 + 3,&DAT_02093c8c);
  param_1[6] = 0;
  param_1[7] = 0;
  param_1[8] = 0;
  *(undefined1 *)(param_1 + 9) = 0;
  *(undefined1 *)((int)param_1 + 0x25) = 0;
  *(undefined2 *)((int)param_1 + 0x26) = 0x524e;
  param_1[10] = FUN_02029f8c;
  param_1[0xb] = FUN_02029f90;
  DAT_020a0cc8 = DAT_020a0cc8 + 1;
  return param_1;
}

