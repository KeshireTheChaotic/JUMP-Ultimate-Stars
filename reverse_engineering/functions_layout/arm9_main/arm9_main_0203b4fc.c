
/* JUS-CLASS jus_HwDisplayMain::jus_HwDisplayMain [class-hardware-role] stores vtable 020972e0 into
   *this (constructor) */

undefined4 * jus_HwDisplayMain::jus_HwDisplayMain(undefined4 *param_1)

{
  int iVar1;
  undefined4 uVar2;
  
  jus_Class_0209737c::jus_Class_0209737c();
  *param_1 = &vftable;
  param_1[299] = 0x7000000;
  param_1[0x12] = 0x4d4f4432;
  iVar1 = FUN_0201a228(8);
  uVar2 = 0;
  if (iVar1 != 0) {
    uVar2 = ScreenInstance_Derived_02093cf4::ScreenInstance_Derived_02093cf4(iVar1,param_1);
  }
  param_1[0x22] = uVar2;
  return param_1;
}

