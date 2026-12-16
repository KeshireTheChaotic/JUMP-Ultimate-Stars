
/* JUS-CLASS CommonWindow::vfunc_25 [class-virtual] slot 25 of vtable 021d37b8 (own slot, not
   inherited) */

void CommonWindow::vfunc_25(int param_1)

{
  int iVar1;
  
  iVar1 = *(int *)(*(int *)(param_1 + 0x138) + 0x10);
  while (iVar1 = iVar1 + -1, -1 < iVar1) {
    FUN_02025908(*(undefined4 *)(param_1 + 0x138),iVar1);
    FUN_02028868();
  }
  ALWidgetBaseImp::vfunc_25(param_1);
  return;
}

