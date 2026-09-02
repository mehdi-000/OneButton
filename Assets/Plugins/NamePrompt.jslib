mergeInto(LibraryManager.library, {

  NamePrompt_Show: function (messagePtr, defaultPtr) {
    try {
      var message = UTF8ToString(messagePtr);
      var defaultValue = UTF8ToString(defaultPtr);
      var result = window.prompt(message, defaultValue);
      if (result === null) result = defaultValue;
      var size = lengthBytesUTF8(result) + 1;
      var ptr = _malloc(size);
      stringToUTF8(result, ptr, size);
      return ptr;
    } catch (e) {
      console.error("[NamePrompt] Show failed", e);
      var fallback = UTF8ToString(defaultPtr);
      var size = lengthBytesUTF8(fallback) + 1;
      var ptr = _malloc(size);
      stringToUTF8(fallback, ptr, size);
      return ptr;
    }
  },

});
