/**
 * electron-builder afterPack dispatcher.
 */
const afterPackLinux = require('./after-pack-linux.cjs');
const afterPackWindows = require('./after-pack-windows.cjs');

module.exports = async function afterPack(context) {
  if (context.electronPlatformName === 'linux') {
    return afterPackLinux(context);
  }
  if (context.electronPlatformName === 'win32') {
    return afterPackWindows(context);
  }
};
