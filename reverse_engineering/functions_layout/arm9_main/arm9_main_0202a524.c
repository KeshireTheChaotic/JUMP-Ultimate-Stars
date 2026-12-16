
/* JUS-CLASS ALWidgetBase_0209c1e0_Part_0209647c::vfunc_07 [class-virtual] slot 7 of vtable 0209647c
   (own slot, not inherited) */

undefined4 * ALWidgetBase_0209c1e0_Part_0209647c::vfunc_07(void)

{
  if ((DAT_020a0e94 & 1) == 0) {
    DAT_020a11d0 = 0;
    DAT_020a11d4 = 0;
    DAT_020a11d8 = 0;
    DAT_020a0e94 = DAT_020a0e94 | 1;
  }
  return &DAT_020a11d0;
}

