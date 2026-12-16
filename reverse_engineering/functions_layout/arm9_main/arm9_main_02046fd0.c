
/* JUS-CLASS ALWidgetBase_0209c1e0_Derived_0209c808::vfunc_05 [class-virtual] slot 5 of vtable
   0209c808 (own slot, not inherited) */

void ALWidgetBase_0209c1e0_Derived_0209c808::vfunc_05(int param_1)

{
  int iVar1;
  undefined4 uVar2;
  
  iVar1 = FUN_0201a228(8);
  uVar2 = 0;
  if (iVar1 != 0) {
    uVar2 = ALWidgetBase_0209c1e0_Derived_0209c808_Part_0209574c::
            ALWidgetBase_0209c1e0_Derived_0209c808_Part_0209574c(iVar1,param_1);
  }
  *(undefined4 *)(param_1 + 0x18) = uVar2;
  return;
}

