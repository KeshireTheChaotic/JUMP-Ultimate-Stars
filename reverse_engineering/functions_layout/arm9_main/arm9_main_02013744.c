
void FUN_02013744(int param_1)

{
  int iVar1;
  
  ALCollision_02094f78_Derived_0209af58::vfunc_25();
  iVar1 = (**(code **)(**(int **)(param_1 + 0x30) + 0x30))();
  if (iVar1 == 0) {
    return;
  }
  if (*(char *)(param_1 + 0x45) == '\0') {
    FUN_0202788c(*(undefined4 *)(*(int *)(param_1 + 0x30) + 0x1c),0xc,FUN_020137a4,param_1);
    *(undefined1 *)(param_1 + 0x45) = 1;
    return;
  }
  return;
}

